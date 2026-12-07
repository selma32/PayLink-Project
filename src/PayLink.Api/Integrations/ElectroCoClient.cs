namespace PayLink.Integrations;

public enum BillerOutcome { Success, Timeout }
public record BillerResult(BillerOutcome Outcome);

public class ElectroCoClient
{
    public ElectroCoClient(HttpClient http, TimeSpan timeout){}

    public Task<BillerResult> GetBillerAsync(string meterNumber)
    => throw new NotImplementedException();
}

