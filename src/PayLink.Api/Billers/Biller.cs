namespace PayLink.Api.Billers;

public class Biller
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";         // ELECTROCO, AQUACO, TOPUPNET, NETCO (unique)
    public string Name { get; set; } = "";
    public BillerCategory Category { get; set; }
    public IntegrationType IntegrationType { get; set; }
    public string? BaseUrl { get; set; }           // NetCo is a file batch, so it has no URL
    public int TimeoutSeconds { get; set; } = 10;  // 10 for live billers (section 2.6)
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}