namespace PayLink.Api.Accounts;

public class Wallet
{
    public Guid Id { get; set; }
    public Guid? UserId { get; set; }       // customer and agent wallets only
    public Guid? BillerId { get; set; }     // biller wallets only (the billers table comes in group 2)
    public WalletType WalletType { get; set; }
    public string Currency { get; set; } = "EGP";
    public int Version { get; set; }        // used later to stop two payments holding the same money
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // there is NO balance property: balances are computed from ledger entries (FR-5)
}