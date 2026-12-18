namespace PayLink.Api.Payments;

public interface IPaymentRepository
{
    Payment? FindByKey(Guid customerId, string idempotencyKey);

    void Add(Payment payment);

    void Update(Payment payment);

    Task<List<Payment>> GetPaymentsDueForRequeryAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    // Finds a payment by its reference and customer.
    Task<Payment?> FindByReferenceAsync(
        string reference,
        Guid customerId,
        CancellationToken cancellationToken = default);

    // Retrieves daily payment totals for the admin report.
    Task<DailyPaymentTotals> GetDailyTotalsAsync(
        DateTime startUtc,
        DateTime endUtc,
        CancellationToken cancellationToken = default);

}