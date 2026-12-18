using PayLink.Api.Payments;

namespace PayLink.Tests.Payments;

public class InMemoryPaymentRepository : IPaymentRepository
{
    private readonly Dictionary<(Guid, string), Payment> _payments = new();

    public int Count => _payments.Count;

    public Payment? FindByKey(Guid customerId, string idempotencyKey)
        => _payments.GetValueOrDefault((customerId, idempotencyKey));

    public void Add(Payment payment)
        => _payments[(payment.CustomerId, payment.IdempotencyKey)] = payment;
    public void Update(Payment payment) { }
}