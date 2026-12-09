
namespace PayLink.Api.Payments;

public class PaymentStatusHistory
{
    public long Id { get; set; }
    public Guid PaymentId { get; set; }
    public PaymentState? FromStatus { get; set; }        // empty on the very first row
    public PaymentState ToStatus { get; set; }
    public string Event { get; set; } = "";              // e.g. BILLER_TIMEOUT, CALLBACK_SUCCESS
    public string? Detail { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}