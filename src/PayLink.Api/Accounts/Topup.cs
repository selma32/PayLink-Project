namespace PayLink.Api.Accounts;

public class Topup
{
    public Guid Id { get; set; }
    public Guid WalletId { get; set; }                // the wallet that is credited
    public TopupSourceType SourceType { get; set; }   // simulated card or agent cash
    public Guid? AgentId { get; set; }                // only for agent cash
    public decimal Amount { get; set; }               // the minimum (10 EGP) lives in system_settings
    public TopupStatus Status { get; set; }
    public string? DeclineReason { get; set; }
    public string IdempotencyKey { get; set; } = "";  // the same request twice credits only once
    public string RequestHash { get; set; } = "";     // detects the same key with different parameters
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}