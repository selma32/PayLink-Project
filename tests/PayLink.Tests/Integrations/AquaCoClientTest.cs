using System.Globalization;
using System.Net;
using System.Text;
using System.Xml.Linq;
using PayLink.Api.Integrations;

namespace PayLink.Tests.Integrations;

public class AquaCoClientTest
{
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Aq = "http://aquaco.example/water";

    // ---------- Test doubles ----------

    private class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
            => throw new HttpRequestException("connection refused");
    }

    private class StubHandler(HttpStatusCode code, string responseBody = "") : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public string? Path { get; private set; }
        public string? ContentType { get; private set; }
        public string? SentBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            Method = request.Method;
            Path = request.RequestUri!.PathAndQuery;
            ContentType = request.Content?.Headers.ContentType?.MediaType;
            SentBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);

            return new HttpResponseMessage(code)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "text/xml")
            };
        }
    }

    // ---------- Helpers ----------

    private static AquaCoClient Client(HttpMessageHandler handler, int timeoutMs = 10_000) =>
        new(new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost"),
            Timeout = TimeSpan.FromMilliseconds(timeoutMs)
        });

    /// A SOAP reply shaped exactly like the mock's.
    private static string Reply(string op, string code, string text, string extra = "") =>
        $"""<soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/"><soap:Body><{op} xmlns="http://aquaco.example/water"><ResultCode>{code}</ResultCode><ResultText>{text}</ResultText>{extra}</{op}></soap:Body></soap:Envelope>""";

    private const string FaultReply =
        """<soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/"><soap:Body><soap:Fault><faultcode>Client</faultcode><faultstring>Malformed SOAP request</faultstring></soap:Fault></soap:Body></soap:Envelope>""";

    private static XElement SentOperation(StubHandler h) =>
        XDocument.Parse(h.SentBody!).Root!.Element(Soap + "Body")!.Elements().Single();

    private static string? Sent(XElement op, string field) => op.Element(Aq + field)?.Value;

    // ---------- Inquiry ----------

    [Fact]
    public async Task Inquire_WhenBillExists_ReturnsSuccessWithAmount()
    {
        var handler = new StubHandler(HttpStatusCode.OK, Reply("GetBillResponse", "0", "OK",
            "<AccountNo>W-1001</AccountNo><BillAmount>120.75</BillAmount><Currency>EGP</Currency>"));

        var result = await Client(handler).InquireAsync("W-1001");

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal(120.75m, result.Amount);
        Assert.Equal("EGP", result.Currency);
    }

    [Fact]
    public async Task Inquire_SendsGetBillRequestWithAccountNumber_ToAquacoEndpoint()
    {
        var handler = new StubHandler(HttpStatusCode.OK, Reply("GetBillResponse", "AQ-101", "Account not found"));

        await Client(handler).InquireAsync("W-1001");

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("/aquaco", handler.Path);
        Assert.Equal("text/xml", handler.ContentType);
        var op = SentOperation(handler);
        Assert.Equal(Aq + "GetBillRequest", op.Name);
        Assert.Equal("W-1001", Sent(op, "AccountNo"));
    }

    [Fact]
    public async Task Inquire_AccountNotFound_ReturnsNotFound()
    {
        var handler = new StubHandler(HttpStatusCode.OK, Reply("GetBillResponse", "AQ-101", "Account not found"));

        var result = await Client(handler).InquireAsync("W-9999");

        Assert.Equal(BillerOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public async Task Inquire_BillAlreadyPaid_ReturnsFailedWithReason()
    {
        var handler = new StubHandler(HttpStatusCode.OK, Reply("GetBillResponse", "AQ-301", "Bill already paid"));

        var result = await Client(handler).InquireAsync("W-1001");

        Assert.Equal(BillerOutcome.Failed, result.Outcome);
        Assert.Equal("Bill already paid", result.Reason);
    }

    [Fact]
    public async Task Inquire_HttpError_ReturnsFailed()
    {
        var result = await Client(new StubHandler(HttpStatusCode.InternalServerError, FaultReply)).InquireAsync("W-1001");

        Assert.Equal(BillerOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Inquire_MalformedXml_ReturnsFailed()
    {
        var result = await Client(new StubHandler(HttpStatusCode.OK, "not xml")).InquireAsync("W-1001");

        Assert.Equal(BillerOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Inquire_WhenBillerIsSlowerThanTimeout_ReturnsTimeout()
    {
        var result = await Client(new SlowHandler(), timeoutMs: 100).InquireAsync("W-1001");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Inquire_WhenBillerIsUnreachable_ReturnsFailed()
    {
        var result = await Client(new ThrowingHandler()).InquireAsync("W-1001");

        Assert.Equal(BillerOutcome.Failed, result.Outcome);
    }

    // ---------- Payment ----------

    [Fact]
    public async Task Pay_ResultCodeZero_ReturnsSuccessWithTransactionId()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            Reply("PayBillResponse", "0", "OK", "<TxnId>ABC123</TxnId>"));

        var result = await Client(handler).PayAsync("P-1", "W-1001", 120.75m);

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal("ABC123", result.BillerPaymentRef);
        Assert.Equal(120.75m, result.Amount);
    }

    [Fact]
    public async Task Pay_SendsSoapWithReferenceAccountAndAmount()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            Reply("PayBillResponse", "0", "OK", "<TxnId>X</TxnId>"));

        await Client(handler).PayAsync("P-1", "W-1001", 120.75m);

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("/aquaco", handler.Path);
        var op = SentOperation(handler);
        Assert.Equal(Aq + "PayBillRequest", op.Name);
        Assert.Equal("P-1", Sent(op, "PaymentRef"));
        Assert.Equal("W-1001", Sent(op, "AccountNo"));
        Assert.Equal("120.75", Sent(op, "PaidAmount"));
    }

    [Fact]
    public async Task Pay_AmountIsAlwaysSentWithDotDecimalSeparator()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR"); // would format 120,75
            var handler = new StubHandler(HttpStatusCode.OK,
                Reply("PayBillResponse", "0", "OK", "<TxnId>X</TxnId>"));

            await Client(handler).PayAsync("P-1", "W-1001", 120.75m);

            Assert.Equal("120.75", Sent(SentOperation(handler), "PaidAmount"));
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    [Fact]
    public async Task Pay_Overpayment_IsRefusedDirectlyWithReason_NotUnknown()   // hard case 3
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            Reply("PayBillResponse", "AQ-201", "Payment exceeds bill amount"));

        var result = await Client(handler).PayAsync("P-1", "W-1001", 999m);

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
        Assert.Equal("Payment exceeds bill amount", result.Reason);
    }

    [Theory]
    [InlineData("AQ-101", "Account not found")]
    [InlineData("AQ-301", "Bill already paid")]
    [InlineData("AQ-302", "Account suspended")]
    [InlineData("AQ-400", "Missing or invalid field")]
    [InlineData("AQ-999", "Some new error")]
    public async Task Pay_AnyOtherErrorCode_IsRefusedWithBillerText(string code, string text)
    {
        var handler = new StubHandler(HttpStatusCode.OK, Reply("PayBillResponse", code, text));

        var result = await Client(handler).PayAsync("P-1", "W-1001", 100m);

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
        Assert.Equal(text, result.Reason);
    }

    [Fact]
    public async Task Pay_InternalServiceError_StaysUnknown()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            Reply("PayBillResponse", "AQ-500", "Internal service error"));

        var result = await Client(handler).PayAsync("P-1", "W-1001", 100m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_Http500_StaysUnknown()
    {
        var result = await Client(new StubHandler(HttpStatusCode.InternalServerError, FaultReply))
            .PayAsync("P-1", "W-1001", 100m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_SoapFaultWith200_StaysUnknown()
    {
        var result = await Client(new StubHandler(HttpStatusCode.OK, FaultReply))
            .PayAsync("P-1", "W-1001", 100m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_MalformedXml_StaysUnknown()
    {
        var result = await Client(new StubHandler(HttpStatusCode.OK, "garbage"))
            .PayAsync("P-1", "W-1001", 100m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_EmptyBody_StaysUnknown()   // the exact bug: wrong route, empty reply
    {
        var result = await Client(new StubHandler(HttpStatusCode.NotFound))
            .PayAsync("P-1", "W-1001", 100m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_WhenBillerIsSlowerThanTimeout_ReturnsTimeout()   // hard case 2
    {
        var result = await Client(new SlowHandler(), timeoutMs: 100).PayAsync("P-1", "W-1001", 100m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_WhenBillerIsUnreachable_StaysUnknown()
    {
        var result = await Client(new ThrowingHandler()).PayAsync("P-1", "W-1001", 100m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    // ---------- Re-query ----------

    [Fact]
    public async Task Requery_Paid_ReturnsSuccessWithTransactionId()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            Reply("QueryPaymentResponse", "0", "OK", "<Status>PAID</Status><TxnId>ABC123</TxnId>"));

        var result = await Client(handler).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal("ABC123", result.BillerPaymentRef);
        Assert.Equal("/aquaco", handler.Path);
        var op = SentOperation(handler);
        Assert.Equal(Aq + "QueryPaymentRequest", op.Name);
        Assert.Equal("P-1", Sent(op, "PaymentRef"));
    }

    [Fact]
    public async Task Requery_PaymentNotFound_ReturnsRefused()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            Reply("QueryPaymentResponse", "AQ-404", "Payment not found"));

        var result = await Client(handler).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
        Assert.Equal("Payment not found at biller", result.Reason);
    }

    [Fact]
    public async Task Requery_InternalServiceError_StaysUnknown()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            Reply("QueryPaymentResponse", "AQ-500", "Internal service error"));

        var result = await Client(handler).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Requery_Http500_StaysUnknown()
    {
        var result = await Client(new StubHandler(HttpStatusCode.InternalServerError, FaultReply)).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Requery_EmptyBody_StaysUnknown_NeverRefundsOnAnUnreadableAnswer()
    {
        var result = await Client(new StubHandler(HttpStatusCode.NotFound)).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Requery_WhenBillerIsUnreachable_StaysUnknown()
    {
        var result = await Client(new ThrowingHandler()).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }
}