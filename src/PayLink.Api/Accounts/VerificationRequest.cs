namespace PayLink.Api.Accounts;

public class VerificationRequest
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public ReviewStatus Status { get; set; } = ReviewStatus.Pending;
    public Guid? ReviewedBy { get; set; }          // the admin
    public string? Reason { get; set; }
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
}