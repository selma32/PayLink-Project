namespace PayLink.Api.Integrations;

public class ElectroCoClient
{
    private readonly HttpClient _http;
    private readonly TimeSpan _timeout;

    public ElectroCoClient(HttpClient http, TimeSpan timeout)
    {
        _http = http;
        _timeout = timeout;
    }

    public async Task<BillerResult> GetBillerAsync(string meterNumber)
    {
        using var cts = new CancellationTokenSource(_timeout);
        try
        {
            using var response = await _http.GetAsync($"/bills/{meterNumber}", cts.Token);
            return new BillerResult(BillerOutcome.Success);
        }
        catch (OperationCanceledException)
        {
            return new BillerResult(BillerOutcome.Timeout);
        }
    }
}

