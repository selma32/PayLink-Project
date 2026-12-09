namespace PayLink.Api.Fees;

public class Commission
{
    public Guid Id { get; set; }
    public Guid PaymentId { get; set; }                  // one commission per payment
    public Guid AgentId { get; set; }
    public long LedgerEntryId { get; set; }              // the credit to the agent's wallet
    public decimal Rate { get; set; }                    // 0.40
    public decimal Amount { get; set; }                  // 40% of the fee, only when the payment is Completed
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}