using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using PayLink.Api.Integrations;
using Xunit;

namespace PayLink.Tests.Integrations;

public class ElectroCoSigningHandlerTests
{
    private const string Secret = "test-secret";
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private class CaptureHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Seen { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private static (HttpClient Http, CaptureHandler Capture) Build()
    {
        var capture = new CaptureHandler();

        var signer = new ElectroCoSigningHandler(
            Options.Create(new ElectroCoOptions { SigningSecret = Secret }), new FixedClock(Now))
        { InnerHandler = capture };

        return (new HttpClient(signer) { BaseAddress = new Uri("http://localhost") }, capture);
    }

    private static string Expected(string method, string pathAndQuery, string body) =>
        Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(Secret),
            Encoding.UTF8.GetBytes($"{method}\n{pathAndQuery}\n{Now.ToUnixTimeSeconds()}\n{body}")));


    [Fact]
    public async Task Post_AddsTimestampAndSignatureOfMethodPathTimestampAndBody()
    {
        var (http, capture) = Build();
        const string body = """{"payment_ref":"P-1"}""";

        await http.PostAsync("/v2/payments", new StringContent(body, Encoding.UTF8, "application/json"));

        var headers = capture.Seen!.Headers;
        Assert.Equal(Now.ToUnixTimeSeconds().ToString(), headers.GetValues("X-Timestamp").Single());
        Assert.Equal(Expected("POST", "/v2/payments", body), headers.GetValues("X-Signature").Single());
    }

    [Fact]
    public async Task Get_SignsAnEmptyBody()
    {
        var (http, capture) = Build();

        await http.GetAsync("/v2/bills/12345");

        Assert.Equal(Expected("GET", "/v2/bills/12345", ""),
            capture.Seen!.Headers.GetValues("X-Signature").Single());
    }

    [Fact]
    public async Task ChangingTheBody_ChangesTheSignature()
    {
        var (http, capture) = Build();

        await http.PostAsync("/v2/payments", new StringContent("a"));
        var first = capture.Seen!.Headers.GetValues("X-Signature").Single();
        await http.PostAsync("/v2/payments", new StringContent("b"));
        var second = capture.Seen!.Headers.GetValues("X-Signature").Single();

        Assert.NotEqual(first, second);
    }
}