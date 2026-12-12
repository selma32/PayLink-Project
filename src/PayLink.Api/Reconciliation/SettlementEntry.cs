namespace PayLink.Api.Reconciliation;

public class SettlementEntry
{
    public Guid Id { get; set; }
    public Guid SettlementFileId { get; set; }
    public string PaymentReference { get; set; } = "";  // the reference PayLink sent; no foreign key, it may be unknown to us
    public decimal Amount { get; set; }
    public DateTime PaidAt { get; set; }
}