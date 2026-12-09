namespace PayLink.Api.Integrations;

public enum InteractionType { Inquiry, Payment, Requery, Callback }
public enum InteractionOutcome { Success, Refused, Timeout, Duplicate, Conflict, Early, NotFound }

public class BillerInteraction
{
    public long Id { get; set; }
    public Guid BillerId { get; set; }
    public Guid? PaymentId { get; set; }            // empty if the payment is not found
    public string? PaymentReference { get; set; }   // kept even if the payment is not found
    public InteractionType InteractionType { get; set; }
    public InteractionOutcome Outcome { get; set; }
    public string? RequestPayload { get; set; }
    public string? ResponsePayload { get; set; }
    public int DurationMs { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}