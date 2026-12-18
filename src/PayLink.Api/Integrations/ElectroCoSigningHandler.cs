using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace PayLink.Api.Integrations;

// ElectroCo v2: every request carries X-Timestamp and X-Signature.
// Signature = hex HMAC-SHA256(secret, "METHOD\nPATH+QUERY\nTIMESTAMP\nBODY").
public class ElectroCoSigningHandler(IOptions<ElectroCoOptions> options, TimeProvider clock) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        var timestamp = clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

        request.Headers.Add("X-Timestamp", timestamp);
        request.Headers.Add("X-Signature", Sign(
            options.Value.SigningSecret, request.Method.Method, request.RequestUri!.PathAndQuery, timestamp, body));

        return await base.SendAsync(request, ct);
    }

    private static string Sign(string secret, string method, string pathAndQuery, string timestamp, string body)
    {
        var data = $"{method}\n{pathAndQuery}\n{timestamp}\n{body}";
        return Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(data)));
    }
}