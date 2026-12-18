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

    // Retrieves Unknown payments that need a re-query schedule or are due for re-query.
    public async Task<List<Payment>> GetPaymentsDueForRequeryAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        return await _db.Payments
            .Where(p =>
                p.Status == PaymentState.Unknown &&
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
}
