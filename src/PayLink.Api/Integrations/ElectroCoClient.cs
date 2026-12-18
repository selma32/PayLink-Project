using System.Net;

namespace PayLink.Api.Integrations;

public class ElectroCoClient
{
    private readonly HttpClient _http;

    public ElectroCoClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<BillerResult> InquireAsync(string meterNumber, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.GetAsync($"/bills/{Uri.EscapeDataString(meterNumber)}", ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return new BillerResult(BillerOutcome.NotFound, Reason: "Bill not found");

            if (!response.IsSuccessStatusCode)
                return new BillerResult(BillerOutcome.Failed, Reason: $"HTTP {(int)response.StatusCode}");

            var bill = await _http.GetFromJsonAsync<ElectroCoBillResponse>(
                $"/bills/{Uri.EscapeDataString(meterNumber)}", ct
            );

            return bill is null
                ? new BillerResult(BillerOutcome.Failed)
                : new BillerResult(BillerOutcome.Success, bill.Amount, bill.Currency);
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Failed); }
    }

    public async Task<BillerResult> PayAsync(string paymentReference, string meterNumber, decimal amount, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.PostAsJsonAsync("/payments",
                new ElectroCoPaymentRequest(paymentReference, meterNumber, amount), ct
                );

            if ((int)response.StatusCode is >= 400 and < 500)
                return new BillerResult(BillerOutcome.Refused, Reason: $"HTTP {(int)response.StatusCode}");

            if (!response.IsSuccessStatusCode)
                return new BillerResult(BillerOutcome.Refused, Reason: $"HTTP {(int)response.StatusCode}");

            var body = await response.Content.ReadFromJsonAsync<ElectroCoPaymentResponse>(cancellationToken: ct);

            return new BillerResult(BillerOutcome.Success, amount, "EGP", body?.ReceiptId);
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Failed); }
    }
    public async Task<BillerResult> RequeryAsync(string paymentReference, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.GetAsync($"/payments/{Uri.EscapeDataString(paymentReference)}", ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new BillerResult(BillerOutcome.Refused, Reason: "Payment not found at biller");
            if (!response.IsSuccessStatusCode)
                return new BillerResult(BillerOutcome.Timeout, Reason: $"HTTP {(int)response.StatusCode}");

            var body = await response.Content.ReadFromJsonAsync<ElectroCoPaymentResponse>(cancellationToken: ct);
            return MapStatus(body, null);
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Failed); }
    }

    private record ElectroCoBillResponse(string MeterNumber, decimal Amount, string Currency);
    private record ElectroCoPaymentRequest(string Reference, string MeterNumber, decimal Amount);
    private record ElectroCoPaymentResponse(string ReceiptId, string Status);

    private static BillerResult MapStatus(ElectroCoPaymentResponse? body, decimal? amount) =>
    body?.Status?.ToUpperInvariant() switch
    {
        "PAID" or "SUCCESS" => new BillerResult(BillerOutcome.Success, amount, "EGP", body.ReceiptId),
        "REFUSED" or "FAILED" => new BillerResult(BillerOutcome.Refused, Reason: body.Status),
        _ => new BillerResult(BillerOutcome.Timeout, Reason: "Unclear biller status") // unknown => stay Unknown
    };

}

