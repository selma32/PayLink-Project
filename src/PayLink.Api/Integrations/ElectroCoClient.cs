using System.Net;
using System.Text.Json.Serialization;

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
            var response = await _http.GetAsync($"/v2/bills/{Uri.EscapeDataString(meterNumber)}", ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return new BillerResult(BillerOutcome.NotFound, Reason: "Bill not found");

            if (!response.IsSuccessStatusCode)
                return new BillerResult(BillerOutcome.Failed, Reason: $"HTTP {(int)response.StatusCode}");

            var bill = await response.Content.ReadFromJsonAsync<ElectroCoBillResponse>(cancellationToken: ct);

            return bill is null
                ? new BillerResult(BillerOutcome.Failed)
                : new BillerResult(BillerOutcome.Success, ToPounds(bill.AmountDuePiasters), bill.CurrencyCode);
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Timeout); }
    }

    public async Task<BillerResult> PayAsync(string paymentReference, string meterNumber, decimal amount, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.PostAsJsonAsync("/v2/payments",
                new ElectroCoPaymentRequest(paymentReference, meterNumber, ToPiasters(amount)), ct);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return new BillerResult(BillerOutcome.Timeout, Reason: $"HTTP {(int)response.StatusCode}");

            if ((int)response.StatusCode is >= 400 and < 500)
                return new BillerResult(BillerOutcome.Refused, Reason: $"HTTP {(int)response.StatusCode}");

            if (!response.IsSuccessStatusCode)
                return new BillerResult(BillerOutcome.Timeout, Reason: $"HTTP {(int)response.StatusCode}");

            var body = await response.Content.ReadFromJsonAsync<ElectroCoPaymentResponse>(cancellationToken: ct);
            return MapStatus(body, amount);
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Timeout); }
    }
    public async Task<BillerResult> RequeryAsync(string paymentReference, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.GetAsync($"/v2/payments/{Uri.EscapeDataString(paymentReference)}", ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return new BillerResult(BillerOutcome.Refused, Reason: "Payment not found at biller");

            if (!response.IsSuccessStatusCode)
                return new BillerResult(BillerOutcome.Timeout, Reason: $"HTTP {(int)response.StatusCode}");

            var body = await response.Content.ReadFromJsonAsync<ElectroCoPaymentResponse>(cancellationToken: ct);
            return MapStatus(body, null);
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Timeout); }
    }

    private static long ToPiasters(decimal pounds) =>
        (long)decimal.Round(pounds * 100m, 0, MidpointRounding.AwayFromZero);

    private static decimal ToPounds(long piasters) => piasters / 100m;

    private record ElectroCoBillResponse(
        [property: JsonPropertyName("meter_no")] string MeterNo,
        [property: JsonPropertyName("amount_due_piasters")] long AmountDuePiasters,
        [property: JsonPropertyName("currency_code")] string CurrencyCode
    );
    private record ElectroCoPaymentRequest(
        [property: JsonPropertyName("payment_ref")] string PaymentRef,
        [property: JsonPropertyName("meter_no")] string MeterNo,
        [property: JsonPropertyName("amount_piasters")] long AmountPiasters);
    private record ElectroCoPaymentResponse(
        [property: JsonPropertyName("receipt_no")] string ReceiptNo,
        [property: JsonPropertyName("payment_status")] string PaymentStatus
    );

    private static BillerResult MapStatus(ElectroCoPaymentResponse? body, decimal? amount) =>
        body?.PaymentStatus?.ToUpperInvariant()
        switch
        {
            "PAID" or "SUCCESS" => new BillerResult(BillerOutcome.Success, amount, "EGP", body.ReceiptNo),
            "REFUSED" or "FAILED" => new BillerResult(BillerOutcome.Refused, Reason: body.PaymentStatus),
            _ => new BillerResult(BillerOutcome.Timeout, Reason: "Unclear biller status") // unknown => stay Unknown
        };

}

