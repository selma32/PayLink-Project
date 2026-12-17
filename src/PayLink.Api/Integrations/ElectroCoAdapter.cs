namespace PayLink.Api.Integrations;

public class ElectroCoAdapter : IBillerAdapter
{
    private readonly ElectroCoClient _client;
    public string BillerCode => "ELECTROCO";

    public ElectroCoAdapter(ElectroCoClient client)
    {
        _client = client;        
    }

    public Task<BillerResult> GetBillerAsync(string meterNumber)
    {
        return _client.GetBillerAsync(meterNumber);
    }
}