namespace PayLink.Api.Integrations;

public interface IBillerAdapter
{
    String BillerCode { get; }
    Task<BillerResult> GetBillerAsync(string meterNumber);
}