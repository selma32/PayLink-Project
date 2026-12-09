namespace PayLink.Api.Payments;

public class Payment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Reference { get; init; }
    public required Guid CustomerId { get; init; }
    public Guid? AgentId { get; init; }
    public required Guid ServiceId { get; init; }
    public decimal BillAmount { get; init; }
    public decimal FeeAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public required string IdempotencyKey { get; init; }
    public required string RequestHash { get; init; }
    public PaymentState Status { get; set; } = PaymentState.Initiated;
    public string? FailureReason { get; set; }
    public string? BillerPaymentRef { get; set; }
    public int RequeryCount { get; set; }
    public DateTime? NextRequeryAt { get; set; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

}