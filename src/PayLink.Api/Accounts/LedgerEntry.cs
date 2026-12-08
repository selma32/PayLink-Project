namespace PayLink.Api.Accounts;

public class LedgerEntry
{
    public long Id { get; set; }                 // a counting number (1, 2, 3...) instead of a Guid
    public Guid TransactionId { get; set; }      // groups all entries of one money movement; they add up to 0
    public Guid WalletId { get; set; }
    public LedgerEntryType EntryType { get; set; }
    public BalanceBucket Bucket { get; set; }
    public decimal Amount { get; set; }          // signed: + credit, - debit. decimal = exact money
    public Guid? PaymentId { get; set; }         // no foreign key yet (payments table comes in group 3)
    public Guid? TopupId { get; set; }           // no foreign key yet
    public Guid? RefundRequestId { get; set; }   // no foreign key yet
    public long? ReversesEntryId { get; set; }   // corrections are new entries that point to the old one
    public Guid? CreatedBy { get; set; }         // empty = done by a system job
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}