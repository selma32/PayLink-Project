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
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                return new BillerResult(BillerOutcome.Refused, Reason: "Payment not found at biller");
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<ElectroCoPaymentResponse>(cancellationToken: ct);
            return new BillerResult(BillerOutcome.Success, BillerPaymentRef: body?.ReceiptId);
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Failed); }
    }

    private record ElectroCoBillResponse(string MeterNumber, decimal Amount, string Currency);
    private record ElectroCoPaymentRequest(string Reference, string MeterNumber, decimal Amount);
    private record ElectroCoPaymentResponse(string ReceiptId, string Status);

}

