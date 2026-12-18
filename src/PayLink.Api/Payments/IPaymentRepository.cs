namespace PayLink.Api.Payments;

public interface IPaymentRepository
{
    Payment? FindByKey(Guid customerId, string idempotencyKey);
    void Add(Payment payment);
    void Update(Payment payment);
}