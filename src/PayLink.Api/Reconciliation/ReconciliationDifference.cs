namespace PayLink.Api.Reconciliation;

public enum DifferenceType { FailedButSettled, CompletedNotInFile, UnknownEntry, AmountMismatch }
public enum DifferenceReviewStatus { Open, Reviewed }

public class ReconciliationDifference
{
    public Guid Id { get; set; }
    public Guid SettlementFileId { get; set; }
    public Guid? PaymentId { get; set; }               // empty if the entry is unknown to PayLink
    public Guid? SettlementEntryId { get; set; }       // empty if the payment is missing from the file
    public DifferenceType DifferenceType { get; set; }
    public DifferenceReviewStatus ReviewStatus { get; set; } = DifferenceReviewStatus.Open;
    public Guid? ReviewedBy { get; set; }
    public string? Note { get; set; }
}