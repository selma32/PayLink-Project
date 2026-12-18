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
    public async Task Inquire_WhenBillerIsSlowerThanTimeout_ReturnsTimeout()
    {
        var client = Client(new SlowHandler(), timeoutMs: 100);

        var result = await client.InquireAsync("12345");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Inquire_Success_ReturnsAmountAndCurrency()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """{"meterNumber":"12345","amount":350.00,"currency":"EGP"}""");

        var result = await Client(handler).InquireAsync("12345");

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal(350.00m, result.Amount);
        Assert.Equal("EGP", result.Currency);
        Assert.Equal("/bills/12345", handler.Path);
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


    // ---------- Payment ----------

    [Fact]
    public async Task Pay_WhenBillerIsSlowerThanTimeout_ReturnsTimeout()
    {
        var client = Client(new SlowHandler(), timeoutMs: 100);

        var result = await client.PayAsync("P-1", "12345", 350.00m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);   // hard case 2: becomes Unknown, money stays held
    }

    [Fact]
    public async Task Pay_PaidResponse_ReturnsSuccessWithReceipt()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"receiptId":"R-77","status":"PAID"}""");

        var result = await Client(handler).PayAsync("P-1", "12345", 350.00m);

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal("R-77", result.BillerPaymentRef);
        Assert.Equal(350.00m, result.Amount);
    }

    [Fact]
    public async Task Pay_SendsReferenceMeterAndAmount_ToThePaymentsEndpoint()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"receiptId":"R-1","status":"PAID"}""");

        await Client(handler).PayAsync("P-1", "12345", 350.00m);

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("/payments", handler.Path);
        Assert.Contains("P-1", handler.SentBody);
        Assert.Contains("12345", handler.SentBody);
        Assert.Contains("350", handler.SentBody);
    }

    [Fact]
    public async Task Pay_400_ReturnsRefused()
    {
        var handler = new StubHandler(HttpStatusCode.BadRequest, """{"error":"Payment refused"}""");

        var result = await Client(handler).PayAsync("P-1", "REFUSE", 350.00m);

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
    }

    [Fact]
    public async Task Pay_500_ReturnsTimeout_BecauseTheOutcomeIsUnknown()
    {
        var result = await Client(new StubHandler(HttpStatusCode.InternalServerError))
            .PayAsync("P-1", "12345", 350.00m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);   // never refund when we are not sure
    }

    [Fact]
    public async Task Pay_UnclearStatusInBody_ReturnsTimeout()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"receiptId":"R-1","status":"PENDING"}""");

        var result = await Client(handler).PayAsync("P-1", "12345", 350.00m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_RefusedStatusInBody_ReturnsRefused()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"receiptId":"","status":"REFUSED"}""");

        var result = await Client(handler).PayAsync("P-1", "12345", 350.00m);

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
    }

    // ---------- Re-query ----------

    [Fact]
    public async Task Requery_PaidResponse_ReturnsSuccess()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"receiptId":"R-9","status":"PAID"}""");

        var result = await Client(handler).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal("R-9", result.BillerPaymentRef);
        Assert.Equal("/payments/P-1", handler.Path);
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
        var handler = new StubHandler(HttpStatusCode.OK, """{"receiptId":"R-9","status":"PROCESSING"}""");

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
