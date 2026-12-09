namespace PayLink.Api.Accounts;

public class RefundRequest
{
    public Guid Id { get; set; }
    public Guid PaymentId { get; set; }
    public Guid CustomerId { get; set; }
    public ReviewStatus Status { get; set; } = ReviewStatus.Pending;
    public string? CustomerReason { get; set; }
    public Guid? ReviewedBy { get; set; }          // the support employee
    public string? ReviewReason { get; set; }
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
}