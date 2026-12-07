namespace PayLink.Payments;

public record PaymentRequest(
    Guid CustomerId,
    Guid ServiceId,
    string IdempotencyKey,
    decimal BillAmount,
    string BillReference);