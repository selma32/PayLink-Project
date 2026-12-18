using System.Net;
using Microsoft.Extensions.Options;

namespace PayLink.Api.Integrations;

public class TopUpNetClient(HttpClient http, IOptions<TopUpNetOptions> options)
{
    public async Task<BillerResult> PayAsync(string paymentReference, string phoneNumber,
        decimal amount, CancellationToken ct = default)
    {
        try
        {
            var response = await http.PostAsJsonAsync("/topups",
                new TopUpRequest(paymentReference, phoneNumber, amount, options.Value.CallbackUrl), ct);

            if (response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Accepted)
            {
                var body = await response.Content.ReadFromJsonAsync<TopUpResponse>(cancellationToken: ct);
                return new BillerResult(BillerOutcome.Accepted, amount, "EGP", body?.TopupId);
            }

            if ((int)response.StatusCode is >= 400 and < 500)
                return new BillerResult(BillerOutcome.Refused, Reason: $"HTTP {(int)response.StatusCode}");

            // 5xx: we do not know if the biller got it, so the payment stays Unknown
            return new BillerResult(BillerOutcome.Timeout, Reason: $"HTTP {(int)response.StatusCode}");
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Failed); }
    }

    public async Task<BillerResult> RequeryAsync(string paymentReference, CancellationToken ct = default)
    {
        try
        {
            var response = await http.GetAsync($"/topups/{Uri.EscapeDataString(paymentReference)}", ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return new BillerResult(BillerOutcome.Refused, Reason: "Top-up not found at biller");
            if (!response.IsSuccessStatusCode)
                return new BillerResult(BillerOutcome.Timeout, Reason: $"HTTP {(int)response.StatusCode}");

            var body = await response.Content.ReadFromJsonAsync<TopUpResponse>(cancellationToken: ct);
            return body?.Status?.ToUpperInvariant() switch
            {
                "SUCCESS" => new BillerResult(BillerOutcome.Success, null, "EGP", body.TopupId),
                "FAILED" => new BillerResult(BillerOutcome.Refused, Reason: body.Status),
                "ACCEPTED" => new BillerResult(BillerOutcome.Accepted),   // still processing: stay Unknown
                _ => new BillerResult(BillerOutcome.Timeout, Reason: "Unclear biller status")
            };
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Failed); }
    }


    private record TopUpRequest(string Reference, string PhoneNumber, decimal Amount, string CallbackUrl);
    private record TopUpResponse(string TopupId, string Status);
}
