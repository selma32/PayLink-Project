using PayLink.Api.Payments;

namespace PayLink.Tests.Payments;

// Provides an in-memory implementation of the payment repository for tests.
public class InMemoryPaymentRepository : IPaymentRepository
{
    private readonly Dictionary<(Guid, string), Payment> _payments = new();

    public int Count => _payments.Count;

    // Finds a payment using its customer ID and idempotency key.
    public Payment? FindByKey(Guid customerId, string idempotencyKey)
        => _payments.GetValueOrDefault((customerId, idempotencyKey));

    // Adds a payment to the in-memory collection.
    public void Add(Payment payment)
        => _payments[(payment.CustomerId, payment.IdempotencyKey)] = payment;

    // Updates are already reflected because the dictionary stores payment references.
    public void Update(Payment payment) { }

    // Returns Unknown payments whose re-query time is due or not scheduled yet.
    public Task<List<Payment>> GetPaymentsDueForRequeryAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var payments = _payments.Values
            .Where(p =>
                p.Status == PaymentState.Unknown &&
                p.RequeryCount < 3 &&
                (p.NextRequeryAt == null || p.NextRequeryAt <= utcNow))
            .ToList();

        return Task.FromResult(payments);
    }
    // Finds a customer's payment by its reference in the in-memory test data.
    public Task<Payment?> FindByReferenceAsync(
        string reference,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var payment = _payments.Values.FirstOrDefault(p =>
            p.Reference == reference &&
            p.CustomerId == customerId);
        return Task.FromResult(payment);
    }

}
