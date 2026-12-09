namespace PayLink.Api.Payments;

public class IdempotencyConflictException : Exception
{
    public IdempotencyConflictException()
        : base("Idempotency key already used with different data") { }
}