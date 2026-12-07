namespace PayLink.Payments;

public class Payment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Reference { get; init; }
    public required Guid CustomerId { get; init; }
    public required Guid ServiceId { get; init; }
    public decimal BillAmount { get; init; }
    public required string IdempotencyKey { get; init; }
    public required string RequestHash { get; init; }
    public PaymentState Status { get; set; } = PaymentState.Initiated;
}