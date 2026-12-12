namespace PayLink.Api.Data;

public class AuditLog
{
    public long Id { get; set; }
    public Guid? ActorId { get; set; }                 // who. Empty = a system job (re-query, callback, nightly run)
    public string Action { get; set; } = "";           // TOP_UP, HOLD, RELEASE, BLOCK_ACCOUNT, EDIT_FEE, ...
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string Reason { get; set; } = "";           // why. Required: FR-25 says who, when and why
    public string? PaymentReference { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;   // when
}