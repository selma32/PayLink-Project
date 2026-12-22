using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Payments;

// Handles payment data access using Entity Framework Core.
public class PaymentRepository : IPaymentRepository
{
    private readonly AppDbContext _db;

    // Injects the database context.
    public PaymentRepository(AppDbContext db)
    {
        _db = db;
    }

    // Finds an existing payment using its idempotency key.
    public Payment? FindByKey(Guid customerId, string idempotencyKey)
    {
        return _db.Payments.FirstOrDefault(p =>
            p.CustomerId == customerId &&
            p.IdempotencyKey == idempotencyKey);
    }

    // Adds a new payment to the database.
    public void Add(Payment payment)
    {
        _db.Payments.Add(payment);
        _db.SaveChanges();
    }

    // Updates an existing payment in the database.
    public void Update(Payment payment)
    {
        _db.Payments.Update(payment);
        _db.SaveChanges();
    }

    // Retrieves payments that need a re-query schedule or are due for re-query:
    // Unknown ones, and ones left in SentToBiller (lost callback, failed call or crash).
    public async Task<List<Payment>> GetPaymentsDueForRequeryAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        // Give the normal request or callback one minute before stepping in.
        var staleBefore = utcNow.AddMinutes(-1);

        return await _db.Payments
            .Where(p =>
                (p.Status == PaymentState.Unknown ||
                 (p.Status == PaymentState.SentToBiller && p.UpdatedAt <= staleBefore)) &&
                p.RequeryCount < 3 &&
                (p.NextRequeryAt == null || p.NextRequeryAt <= utcNow))
            .ToListAsync(cancellationToken);
    }

    // Finds a payment by reference for a specific customer.
    public async Task<Payment?> FindByReferenceAsync(
        string reference,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        return await _db.Payments
            .Include(p => p.History)
            .FirstOrDefaultAsync(
                p => p.Reference == reference &&
                     p.CustomerId == customerId,
                cancellationToken);
    }

    // Retrieves payment statistics for the specified UTC date range.
    public async Task<DailyPaymentTotals> GetDailyTotalsAsync(
        DateTime startUtc,
        DateTime endUtc,
        CancellationToken cancellationToken = default)
    {
        // Select payments created within the requested date range.
        var payments = _db.Payments
            .Where(p => p.CreatedAt >= startUtc &&
                        p.CreatedAt < endUtc);

        // Aggregate payment counts and successful payment amounts.
        var totals = await payments
            .GroupBy(p => 1)
            .Select(g => new DailyPaymentTotals
            {
                TotalPayments = g.Count(),

                SuccessfulPayments = g.Count(
                    p => p.Status == PaymentState.Completed),

                FailedPayments = g.Count(
                    p => p.Status == PaymentState.Failed ||
                         p.Status == PaymentState.Rejected ||
                         p.Status == PaymentState.Refunded),

                PendingPayments = g.Count(
                    p => p.Status == PaymentState.Initiated ||
                         p.Status == PaymentState.FundsHeld ||
                         p.Status == PaymentState.SentToBiller ||
                         p.Status == PaymentState.Unknown),

                TotalBillAmount = g
                    .Where(p => p.Status == PaymentState.Completed)
                    .Sum(p => (decimal?)p.BillAmount) ?? 0m,

                TotalFees = g
                    .Where(p => p.Status == PaymentState.Completed)
                    .Sum(p => (decimal?)p.FeeAmount) ?? 0m,

                TotalAmount = g
                    .Where(p => p.Status == PaymentState.Completed)
                    .Sum(p => (decimal?)p.TotalAmount) ?? 0m
            })
            .SingleOrDefaultAsync(cancellationToken);

        return totals ?? new DailyPaymentTotals();
    }
}
