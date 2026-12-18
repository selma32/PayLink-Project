using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using PayLink.Api.Integrations;
using Xunit;

namespace PayLink.Tests.Integrations;

public class TopUpNetClientTests
{
    private const string CallbackUrl = "http://localhost:5056/api/callbacks/topupnet";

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

    private static TopUpNetClient Client(HttpMessageHandler handler, int timeoutMs = 10_000) =>
        new(new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost"),
            Timeout = TimeSpan.FromMilliseconds(timeoutMs)
        }, Options.Create(new TopUpNetOptions { CallbackUrl = CallbackUrl }));

    // ---------- Pay ----------

    [Fact]
    public async Task Pay_202_ReturnsAcceptedWithTopupId_NotSuccess()
    {
        var handler = new StubHandler(HttpStatusCode.Accepted, """{"topupId":"T-1","status":"ACCEPTED"}""");

        var result = await Client(handler).PayAsync("P-1", "01012345678", 100m);

        Assert.Equal(BillerOutcome.Accepted, result.Outcome);
        Assert.Equal("T-1", result.BillerPaymentRef);
    }

    [Fact]
    public async Task Pay_SendsReferencePhoneAmountAndCallbackUrl_ToTheTopupsEndpoint()
    {
        var handler = new StubHandler(HttpStatusCode.Accepted, """{"topupId":"T-1","status":"ACCEPTED"}""");

        await Client(handler).PayAsync("P-1", "01012345678", 100m);

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("/topups", handler.Path);
        Assert.Contains("P-1", handler.SentBody);
        Assert.Contains("01012345678", handler.SentBody);
        Assert.Contains("/api/callbacks/topupnet", handler.SentBody);
    }

    [Fact]
    public async Task Pay_400_ReturnsRefused()
    {
        var handler = new StubHandler(HttpStatusCode.BadRequest, """{"error":"Top-up refused"}""");

        var result = await Client(handler).PayAsync("P-1", "REFUSE", 100m);

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
    }

    [Fact]
    public async Task Pay_500_ReturnsTimeout_BecauseTheOutcomeIsUnknown()
    {
        var result = await Client(new StubHandler(HttpStatusCode.InternalServerError))
            .PayAsync("P-1", "01012345678", 100m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_WhenBillerIsSlowerThanTimeout_ReturnsTimeout()
    {
        var result = await Client(new SlowHandler(), timeoutMs: 100).PayAsync("P-1", "01012345678", 100m);

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public async Task Pay_WhenBillerIsUnreachable_ReturnsFailed()
    {
        var result = await Client(new ThrowingHandler()).PayAsync("P-1", "01012345678", 100m);

        Assert.Equal(BillerOutcome.Failed, result.Outcome);
    }

    // ---------- Re-query ----------

    [Theory]
    [InlineData("SUCCESS", BillerOutcome.Success)]
    [InlineData("FAILED", BillerOutcome.Refused)]
    [InlineData("ACCEPTED", BillerOutcome.Accepted)]
    [InlineData("PROCESSING", BillerOutcome.Timeout)]
    public async Task Requery_MapsTheBillerStatus(string status, BillerOutcome expected)
    {
        var handler = new StubHandler(HttpStatusCode.OK, $$"""{"topupId":"T-1","status":"{{status}}"}""");

        var result = await Client(handler).RequeryAsync("P-1");

        Assert.Equal(expected, result.Outcome);
        Assert.Equal("/topups/P-1", handler.Path);
    }

    [Fact]
    public async Task Requery_404_ReturnsRefused_BecauseTheBillerNeverReceivedIt()
    {
        var result = await Client(new StubHandler(HttpStatusCode.NotFound)).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
    }

    [Fact]
    public async Task Requery_WhenBillerIsSlowerThanTimeout_ReturnsTimeout()
    {
        var result = await Client(new SlowHandler(), timeoutMs: 100).RequeryAsync("P-1");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }

    [Fact]
    public void Adapter_UsesTheTopUpNetBillerCode()
    {
        var adapter = new TopUpNetAdapter(Client(new StubHandler(HttpStatusCode.OK)));

        Assert.Equal("TOPUPNET", adapter.BillerCode);
    }
}