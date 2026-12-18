using System.Net;
using System.Text;
using PayLink.Api.Integrations;
using Xunit;

namespace PayLink.Tests.Integrations;

public class ElectroCoClientTests
{
    private class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private class StubHandler(HttpStatusCode code, string json = "{}") : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public string? Path { get; private set; }
        public string? SentBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            Method = request.Method;
            Path = request.RequestUri!.AbsolutePath;
            SentBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);

            return new HttpResponseMessage(code)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }
    }

    private class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
            => throw new HttpRequestException("connection refused");
    }

    private static ElectroCoClient Client(HttpMessageHandler handler, int timeoutMs = 10_000) =>
        new(new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost"),
            Timeout = TimeSpan.FromMilliseconds(timeoutMs)
        });

    [Fact]
    public async Task Inquire_Success_ConvertsPiastersToPounds()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """{"meter_no":"12345","amount_due_piasters":35000,"currency_code":"EGP"}""");

        var result = await Client(handler).InquireAsync("12345");

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal(350.00m, result.Amount);
        Assert.Equal("EGP", result.Currency);
        Assert.Equal("/v2/bills/12345", handler.Path);
    }

    [Fact]
    public async Task Inquire_404_ReturnsNotFound()
    {
        var result = await Client(new StubHandler(HttpStatusCode.NotFound)).InquireAsync("BAD");

        Assert.Equal(BillerOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public async Task Inquire_500_ReturnsFailed()
    {
        var result = await Client(new StubHandler(HttpStatusCode.InternalServerError)).InquireAsync("12345");

        Assert.Equal(BillerOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Inquire_WhenBillerIsUnreachable_ReturnsFailed()
    {
        var result = await Client(new ThrowingHandler()).InquireAsync("12345");

        Assert.Equal(BillerOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Inquire_WhenBillerIsSlowerThanTimeout_ReturnsTimeout()
    {
        var result = await Client(new SlowHandler(), timeoutMs: 100).InquireAsync("12345");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    // ---------- Payment ----------

    [Fact]
    public async Task Pay_SendsV2FieldNamesAndPiasters_ToTheV2Endpoint()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"receipt_no":"R-1","payment_status":"PAID"}""");

        await Client(handler).PayAsync("P-1", "12345", 350.50m);

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("/v2/payments", handler.Path);
        Assert.Contains("\"payment_ref\":\"P-1\"", handler.SentBody);
        Assert.Contains("\"meter_no\":\"12345\"", handler.SentBody);
        Assert.Contains("\"amount_piasters\":35050", handler.SentBody);
    }

    [Fact]
    public async Task Pay_PaidResponse_ReturnsSuccessWithReceipt()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"receipt_no":"R-77","payment_status":"PAID"}""");

        var result = await Client(handler).PayAsync("P-1", "12345", 350.00m);

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal("R-77", result.BillerPaymentRef);
        Assert.Equal(350.00m, result.Amount);
    }

    [Fact]
    public async Task Pay_WhenBillerIsSlowerThanTimeout_ReturnsTimeout()   // hard case 2
    {
        var result = await Client(new SlowHandler(), timeoutMs: 100).PayAsync("P-1", "12345", 350.00m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_400_ReturnsRefused()
    {
        var handler = new StubHandler(HttpStatusCode.BadRequest, """{"error":"Payment refused"}""");

        var result = await Client(handler).PayAsync("P-1", "REFUSE", 350.00m);

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Pay_SignatureRejected_ReturnsTimeout_NeverRefused(HttpStatusCode code)
    {
        // A wrong signing secret is our mistake, not a refusal: keep the money held.
        var result = await Client(new StubHandler(code)).PayAsync("P-1", "12345", 350.00m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_500_ReturnsTimeout_BecauseTheOutcomeIsUnknown()
    {
        var result = await Client(new StubHandler(HttpStatusCode.InternalServerError))
            .PayAsync("P-1", "12345", 350.00m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_UnclearStatusInBody_ReturnsTimeout()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"receipt_no":"R-1","payment_status":"PENDING"}""");

        var result = await Client(handler).PayAsync("P-1", "12345", 350.00m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_RefusedStatusInBody_ReturnsRefused()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"receipt_no":"","payment_status":"REFUSED"}""");

        var result = await Client(handler).PayAsync("P-1", "12345", 350.00m);

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
    }

    // ---------- Re-query ----------

    [Fact]
    public async Task Requery_PaidResponse_ReturnsSuccess()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"receipt_no":"R-9","payment_status":"PAID"}""");

        var result = await Client(handler).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal("R-9", result.BillerPaymentRef);
        Assert.Equal("/v2/payments/P-1", handler.Path);
    }

    [Fact]
    public async Task Requery_404_ReturnsRefused_BecauseTheBillerNeverReceivedIt()
    {
        var result = await Client(new StubHandler(HttpStatusCode.NotFound)).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
    }

    [Fact]
    public async Task Requery_UnclearStatus_ReturnsTimeout_SoThePaymentStaysUnknown()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"receipt_no":"R-9","payment_status":"PROCESSING"}""");

        var result = await Client(handler).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Requery_WhenBillerIsSlowerThanTimeout_ReturnsTimeout()
    {
        var result = await Client(new SlowHandler(), timeoutMs: 100).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

}
