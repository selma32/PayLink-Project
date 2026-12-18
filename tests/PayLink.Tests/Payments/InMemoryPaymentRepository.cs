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

    // Retrieves daily payment statistics from the in-memory payments.
    public Task<DailyPaymentTotals> GetDailyTotalsAsync(
        DateTime startUtc,
        DateTime endUtc,
        CancellationToken cancellationToken = default)
    {
        var payments = _payments.Values
            .Where(p => p.CreatedAt >= startUtc &&
                        p.CreatedAt < endUtc)
            .ToList();
        var successfulPayments = payments
            .Where(p => p.Status == PaymentState.Completed)
            .ToList();

        var totals = new DailyPaymentTotals
        {
            TotalPayments = payments.Count,

            SuccessfulPayments = successfulPayments.Count,

            FailedPayments = payments.Count(p =>
                p.Status == PaymentState.Failed ||
                p.Status == PaymentState.Rejected ||
                p.Status == PaymentState.Refunded),

            PendingPayments = payments.Count(p =>
                p.Status == PaymentState.Initiated ||
                p.Status == PaymentState.FundsHeld ||
                p.Status == PaymentState.SentToBiller ||
                p.Status == PaymentState.Unknown),

            TotalBillAmount = successfulPayments.Sum(p => p.BillAmount),

            TotalFees = successfulPayments.Sum(p => p.FeeAmount),

            TotalAmount = successfulPayments.Sum(p => p.TotalAmount)
        };

        return Task.FromResult(totals);
    }

}
