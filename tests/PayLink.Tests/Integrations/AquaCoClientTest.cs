using System.Net;
using System.Text;
using PayLink.Api.Integrations;

namespace PayLink.Tests.Integrations;

public class AquaCoClientTest
{
    private class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private class StubHandler(HttpStatusCode code, string responseBody = "") : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public string? Path { get; private set; }
        public string? SentBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            Method = request.Method;
            Path = request.RequestUri!.PathAndQuery;
            SentBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);

            return new HttpResponseMessage(code)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/xml")
            };
        }
    }

    private static AquaCoClient Client(HttpMessageHandler handler, int timeoutMs = 10_000) =>
        new(new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost"),
            Timeout = TimeSpan.FromMilliseconds(timeoutMs)
        });

    private class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
            => throw new HttpRequestException("connection refused");
    }

    [Fact]
    public async Task Inquire_WhenBillExists_ReturnsSuccess()
    {
        var handler = new StubHandler(
            HttpStatusCode.OK,
            "<Bill><AmountDue>120.75</AmountDue></Bill>"
        );
        var client = Client(handler);

        var result = await client.InquireAsync("12345");

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal(120.75m, result.Amount);
        Assert.Equal("EGP", result.Currency);
    }

    [Fact]
    public async Task Inquire_404_ReturnsNotFound()
    {
        var handler = new StubHandler(HttpStatusCode.NotFound);

        var client = Client(handler);

        var result = await client.InquireAsync("12345");

        Assert.Equal(BillerOutcome.NotFound, result.Outcome);
    }


    [Fact]
    public async Task Inquire_WhenBillerIsSlowerThanTimeout_ReturnsTimeout()
    {
        var result = await Client(new SlowHandler(), timeoutMs: 100).InquireAsync("12345");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Inquire_500_ReturnsFailed()
    {
        var result = await Client(new StubHandler(HttpStatusCode.InternalServerError)).InquireAsync("12345");

        Assert.Equal(BillerOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Inquire_MalformedXml_ReturnsFailed()
    {
        var result = await Client(new StubHandler(HttpStatusCode.OK, "not xml")).InquireAsync("12345");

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
    public async Task Pay_Code00_ReturnsSuccessWithReceipt()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            "<PayResponse><Code>00</Code><ReceiptNo>A-77</ReceiptNo></PayResponse>");

        var result = await Client(handler).PayAsync("P-1", "12345", 120.75m);

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal("A-77", result.BillerPaymentRef);
        Assert.Equal(120.75m, result.Amount);
    }

    [Fact]
    public async Task Pay_SendsXmlWithReferenceAccountAndAmount_ToPayEndpoint()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            "<PayResponse><Code>00</Code><ReceiptNo>A-1</ReceiptNo></PayResponse>");

        await Client(handler).PayAsync("P-1", "12345", 120.75m);

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("/pay", handler.Path);
        Assert.Contains("<Ref>P-1</Ref>", handler.SentBody);
        Assert.Contains("<AccountNo>12345</AccountNo>", handler.SentBody);
        Assert.Contains("<Amount>120.75</Amount>", handler.SentBody);
    }

    [Fact]
    public async Task Pay_Overpayment_ReturnsRefusedWithReason()   // hard case 3
    {
        var handler = new StubHandler(HttpStatusCode.OK, "<PayResponse><Code>102</Code></PayResponse>");

        var result = await Client(handler).PayAsync("P-1", "12345", 999m);

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
        Assert.Equal("Amount is above the bill amount", result.Reason);
    }

    [Fact]
    public async Task Pay_UnknownErrorCode_ReturnsRefusedWithCodeInReason()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "<PayResponse><Code>999</Code></PayResponse>");

        var result = await Client(handler).PayAsync("P-1", "12345", 100m);

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
        Assert.Contains("999", result.Reason);
    }

    [Fact]
    public async Task Pay_500_ReturnsTimeout_BecauseTheOutcomeIsUnknown()
    {
        var result = await Client(new StubHandler(HttpStatusCode.InternalServerError))
            .PayAsync("P-1", "12345", 100m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_MalformedXml_ReturnsTimeout()
    {
        var result = await Client(new StubHandler(HttpStatusCode.OK, "garbage"))
            .PayAsync("P-1", "12345", 100m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_WhenBillerIsSlowerThanTimeout_ReturnsTimeout()
    {
        var result = await Client(new SlowHandler(), timeoutMs: 100).PayAsync("P-1", "12345", 100m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    // ---------- Re-query ----------

    [Fact]
    public async Task Requery_Code00_ReturnsSuccess()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            "<PayResponse><Code>00</Code><ReceiptNo>A-9</ReceiptNo></PayResponse>");

        var result = await Client(handler).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal("A-9", result.BillerPaymentRef);
        Assert.Equal("/pay/P-1", handler.Path);
    }

    [Fact]
    public async Task Requery_404_ReturnsRefused_BecauseTheBillerNeverReceivedIt()
    {
        var result = await Client(new StubHandler(HttpStatusCode.NotFound)).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
    }

    [Fact]
    public async Task Requery_500_ReturnsTimeout_SoThePaymentStaysUnknown()
    {
        var result = await Client(new StubHandler(HttpStatusCode.InternalServerError)).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }
}