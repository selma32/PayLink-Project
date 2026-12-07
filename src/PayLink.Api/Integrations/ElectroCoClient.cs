namespace PayLink.Integrations;

public enum BillerOutcome { Success, Timeout }
public record BillerResult(BillerOutcome Outcome);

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
            await _http.GetAsync($"/bills/{meterNumber}", cts.Token);
            return new BillerResult(BillerOutcome.Success);
        }
        catch(OperationCanceledException)
        {
            return new BillerResult(BillerOutcome.Timeout);
        }
    }
}

