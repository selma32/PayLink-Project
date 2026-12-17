namespace PayLink.Api.Integrations;

public class ElectroCoClient
{
    private readonly HttpClient _http;

    public ElectroCoClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<BillerResult> GetBillerAsync(string meterNumber)
    {
        try
        {
            var bill = await _http.GetFromJsonAsync<ElectroCoBillResponse>(
                $"/bills/{Uri.EscapeDataString(meterNumber)}"
            );

            if (bill == null)
                return new BillerResult(BillerOutcome.Failed);

            return new BillerResult(
                BillerOutcome.Success,
                bill.Amount,
                bill.Currency
            );
        }
        catch (OperationCanceledException)
        {
            return new BillerResult(BillerOutcome.Timeout);
        }
        catch (HttpRequestException)
        {
            return new BillerResult(BillerOutcome.Failed);
        }
    }

    private record ElectroCoBillResponse(
        string MeterNumber,
        decimal Amount,
        string Currency
    );
}

