namespace PayLink.Payments;

public interface IPaymentRepository
{
    Payment? FindByKey(Guid customerId, string idempotencyKey);
    void Add(Payment payment);
}