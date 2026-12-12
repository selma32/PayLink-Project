namespace PayLink.Api.Reconciliation;

public class SettlementFile
{
    public Guid Id { get; set; }
    public Guid BillerId { get; set; }
    public DateOnly SettlementDate { get; set; }       // one file and one report per biller per day
    public string FileName { get; set; } = "";
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReconciledAt { get; set; }        // empty until the nightly run
    public int MatchedCount { get; set; }
    public int DifferenceCount { get; set; }
}
