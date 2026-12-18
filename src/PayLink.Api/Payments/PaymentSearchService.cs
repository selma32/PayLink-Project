using Microsoft.EntityFrameworkCore;
using PayLink.Api.Billers;
using PayLink.Api.Data;

namespace PayLink.Api.Payments;

public record PaymentHistoryItem(PaymentState? From, PaymentState To, string Event, string? Detail, DateTime At);

public record PaymentDetails(
    string Reference, Guid CustomerId, string CustomerName,
    string BillerName, BillerCategory BillType, string ServiceName,
    decimal BillAmount, decimal FeeAmount, decimal TotalAmount,
    PaymentState Status, string? FailureReason, DateTime CreatedAt,
    IReadOnlyList<PaymentHistoryItem> History);

public class PaymentSearchService
{
    private readonly AppDbContext _db;

    public PaymentSearchService(AppDbContext db) => _db = db;

    // Returns null when no payment has this reference.
    public async Task<PaymentDetails?> FindByReferenceAsync(string reference)
    {
        reference = reference.Trim();

        var payment = await _db.Payments.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Reference == reference);
        if (payment is null) return null;

        var customerName = await _db.Users
            .Where(u => u.Id == payment.CustomerId)
            .Select(u => u.Name).FirstAsync();

        var service = await (
            from s in _db.BillerServices
            join b in _db.Billers on s.BillerId equals b.Id
            where s.Id == payment.ServiceId
            select new { ServiceName = s.Name, BillerName = b.Name, b.Category }
        ).FirstAsync();

        var history = await _db.PaymentStatusHistories.AsNoTracking()
            .Where(h => h.PaymentId == payment.Id)
            .OrderBy(h => h.CreatedAt).ThenBy(h => h.Id)          // chronological order
            .Select(h => new PaymentHistoryItem(h.FromStatus, h.ToStatus, h.Event, h.Detail, h.CreatedAt))
            .ToListAsync();

        return new PaymentDetails(
            payment.Reference, payment.CustomerId, customerName,
            service.BillerName, service.Category, service.ServiceName,
            payment.BillAmount, payment.FeeAmount, payment.TotalAmount,
            payment.Status, payment.FailureReason, payment.CreatedAt, history);
    }
}