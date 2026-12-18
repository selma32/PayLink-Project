using Microsoft.EntityFrameworkCore;
using Npgsql;
using PayLink.Api.Data;
using PayLink.Api.Payments;

namespace PayLink.Api.Accounts;

public enum RefundError { NotFound, Forbidden, NotCompleted, Duplicate, AlreadyReviewed, Invalid }

public class RefundException(RefundError kind, string message) : Exception(message)
{
    public RefundError Kind { get; } = kind;
}

public record RefundRequestInfo(Guid RequestId, string PaymentReference, decimal Amount, ReviewStatus Status,
    string? CustomerReason, string? ReviewReason, DateTime RequestedAt, DateTime? ReviewedAt);

public interface IRefundService
{
    Task<RefundRequestInfo> RequestAsync(Guid customerId, string? paymentReference, string? reason);
    Task<RefundRequestInfo?> GetLatestAsync(Guid customerId, string paymentReference);
    Task<List<RefundRequestInfo>> ListPendingAsync(Guid supportId);
    Task ApproveAsync(Guid requestId, Guid supportId, string reason);
    Task RejectAsync(Guid requestId, Guid supportId, string reason);
}

// US-27: a refund of a Completed payment is a separate record with its own ledger entries.
// The payment itself stays Completed (Q33). The full amount, bill plus fee, goes back (Q34).
public class RefundService : IRefundService
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;

    public RefundService(AppDbContext db, AuditWriter audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<RefundRequestInfo> RequestAsync(Guid customerId, string? paymentReference, string? reason)
    {
        if (string.IsNullOrWhiteSpace(paymentReference))
            throw new RefundException(RefundError.Invalid, "A payment reference is required.");
        if (reason is { Length: > 300 })
            throw new RefundException(RefundError.Invalid, "The reason is too long (300 characters at most).");

        var reference = paymentReference.Trim();

        var isCustomer = await _db.Users.AnyAsync(u => u.Id == customerId && u.Role == UserRole.Customer);
        if (!isCustomer)
            throw new RefundException(RefundError.Forbidden, "Only a customer can ask for a refund.");

        var payment = await _db.Payments.AsNoTracking()
            .Where(p => p.Reference == reference)
            .Select(p => new { p.Id, p.CustomerId, p.Status, p.TotalAmount })
            .FirstOrDefaultAsync()
            ?? throw new RefundException(RefundError.NotFound, "Payment not found.");

        if (payment.CustomerId != customerId)                       // scenario 5
            throw new RefundException(RefundError.Forbidden, "This payment belongs to another customer.");
        if (payment.Status != PaymentState.Completed)               // scenario 4
            throw new RefundException(RefundError.NotCompleted, "Only Completed payments can be refunded.");

        var open = await _db.RefundRequests.AnyAsync(r => r.PaymentId == payment.Id
            && (r.Status == ReviewStatus.Pending || r.Status == ReviewStatus.Approved));
        if (open)                                                   // scenario 6
            throw new RefundException(RefundError.Duplicate, "A refund request for this payment already exists.");

        var request = new RefundRequest
        {
            Id = Guid.NewGuid(),
            PaymentId = payment.Id,
            CustomerId = customerId,
            CustomerReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()
        };
        _db.RefundRequests.Add(request);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // two requests at the same moment: the unique index let only one through
            throw new RefundException(RefundError.Duplicate, "A refund request for this payment already exists.");
        }

        return new RefundRequestInfo(request.Id, reference, payment.TotalAmount, request.Status,
            request.CustomerReason, null, request.RequestedAt, null);
    }

    // the customer reads the answer, and the reason if it was rejected (scenario 3)
    public Task<RefundRequestInfo?> GetLatestAsync(Guid customerId, string paymentReference)
        => (from r in _db.RefundRequests.AsNoTracking()
            join p in _db.Payments.AsNoTracking() on r.PaymentId equals p.Id
            where r.CustomerId == customerId && p.Reference == paymentReference
            orderby r.RequestedAt descending
            select new RefundRequestInfo(r.Id, p.Reference, p.TotalAmount, r.Status,
                r.CustomerReason, r.ReviewReason, r.RequestedAt, r.ReviewedAt))
            .FirstOrDefaultAsync();

    // the pending requests appear for support to review (scenario 1)
    public async Task<List<RefundRequestInfo>> ListPendingAsync(Guid supportId)
    {
        await RequireSupportAsync(supportId);
        return await (from r in _db.RefundRequests.AsNoTracking()
                      join p in _db.Payments.AsNoTracking() on r.PaymentId equals p.Id
                      where r.Status == ReviewStatus.Pending
                      orderby r.RequestedAt
                      select new RefundRequestInfo(r.Id, p.Reference, p.TotalAmount, r.Status,
                          r.CustomerReason, r.ReviewReason, r.RequestedAt, r.ReviewedAt))
            .ToListAsync();
    }

    public async Task ApproveAsync(Guid requestId, Guid supportId, string reason)
    {
        ValidateReason(reason);
        await RequireSupportAsync(supportId);

        var request = await _db.RefundRequests.AsNoTracking()
            .Where(r => r.Id == requestId)
            .Select(r => new { r.PaymentId, r.CustomerId })
            .FirstOrDefaultAsync()
            ?? throw new RefundException(RefundError.NotFound, "Refund request not found.");

        var payment = await _db.Payments.AsNoTracking()
            .Where(p => p.Id == request.PaymentId)
            .Select(p => new { p.Reference, p.TotalAmount })
            .SingleAsync();

        var customerWalletId = await _db.Wallets
            .Where(w => w.UserId == request.CustomerId && w.WalletType == WalletType.Customer)
            .Select(w => w.Id)
            .SingleAsync();

        // Lock the customer's wallet, so two approvals (or an approval and a payment) cannot mix.
        await WalletTransactions.RunLockedAsync(_db, customerWalletId, async () =>
        {
            // "WHERE Status = Pending": only one approval can change the row
            var now = DateTime.UtcNow;
            var rows = await _db.RefundRequests
                .Where(r => r.Id == requestId && r.Status == ReviewStatus.Pending)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.Status, ReviewStatus.Approved)
                    .SetProperty(r => r.ReviewedBy, (Guid?)supportId)
                    .SetProperty(r => r.ReviewedAt, (DateTime?)now)
                    .SetProperty(r => r.ReviewReason, (string?)reason));
            if (rows != 1)
                throw new RefundException(RefundError.AlreadyReviewed, "This request was already reviewed.");

            // The original money movement: the biller received the bill amount, PayLink the fee.
            var originals = await _db.LedgerEntries.AsNoTracking()
                .Where(e => e.PaymentId == request.PaymentId
                    && e.WalletId != customerWalletId
                    && e.Amount > 0
                    && (e.EntryType == LedgerEntryType.Charge || e.EntryType == LedgerEntryType.Fee))
                .ToListAsync();
            var charge = originals.FirstOrDefault(e => e.EntryType == LedgerEntryType.Charge)
                ?? throw new RefundException(RefundError.Invalid, "No charge was found for this payment.");
            var fee = originals.FirstOrDefault(e => e.EntryType == LedgerEntryType.Fee);

            var total = charge.Amount + (fee?.Amount ?? 0m);
            if (total != payment.TotalAmount)
                throw new RefundException(RefundError.Invalid, "The ledger does not match the payment amount.");

            // One ledger transaction: three entries that add up to zero.
            var txId = Guid.NewGuid();
            AddEntry(txId, customerWalletId, total, null);                    // customer gets everything back
            AddEntry(txId, charge.WalletId, -charge.Amount, charge.Id);       // biller gives the bill amount back
            if (fee is not null)
                AddEntry(txId, fee.WalletId, -fee.Amount, fee.Id);            // PayLink gives the fee back

            _audit.Add(supportId, "APPROVE_REFUND", "RefundRequest", requestId.ToString(), reason,
                oldValue: "Pending", newValue: "Approved", paymentReference: payment.Reference);
            return true;

            void AddEntry(Guid transactionId, Guid walletId, decimal amount, long? reversesEntryId)
                => _db.LedgerEntries.Add(new LedgerEntry
                {
                    TransactionId = transactionId,
                    WalletId = walletId,
                    PaymentId = request.PaymentId,
                    RefundRequestId = requestId,
                    EntryType = LedgerEntryType.Refund,
                    Bucket = BalanceBucket.Available,
                    Amount = amount,
                    ReversesEntryId = reversesEntryId,
                    CreatedBy = supportId,
                    Description = $"Refund of payment {payment.Reference}"
                });
        });
    }

    public async Task RejectAsync(Guid requestId, Guid supportId, string reason)
    {
        ValidateReason(reason);
        await RequireSupportAsync(supportId);

        var reference = await (from r in _db.RefundRequests.AsNoTracking()
                               join p in _db.Payments.AsNoTracking() on r.PaymentId equals p.Id
                               where r.Id == requestId
                               select p.Reference).FirstOrDefaultAsync()
            ?? throw new RefundException(RefundError.NotFound, "Refund request not found.");

        await using var tx = await _db.Database.BeginTransactionAsync();

        var now = DateTime.UtcNow;
        var rows = await _db.RefundRequests
            .Where(r => r.Id == requestId && r.Status == ReviewStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, ReviewStatus.Rejected)
                .SetProperty(r => r.ReviewedBy, (Guid?)supportId)
                .SetProperty(r => r.ReviewedAt, (DateTime?)now)
                .SetProperty(r => r.ReviewReason, (string?)reason));
        if (rows != 1)
            throw new RefundException(RefundError.AlreadyReviewed, "This request was already reviewed.");

        _audit.Add(supportId, "REJECT_REFUND", "RefundRequest", requestId.ToString(), reason,
            oldValue: "Pending", newValue: "Rejected", paymentReference: reference);

        await _db.SaveChangesAsync();   // the audit row
        await tx.CommitAsync();         // status and audit row are saved together; the wallet is untouched
    }

    private static void ValidateReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new RefundException(RefundError.Invalid, "A reason is required.");
        if (reason.Length > 300)
            throw new RefundException(RefundError.Invalid, "The reason is too long (300 characters at most).");
    }

    private async Task RequireSupportAsync(Guid supportId)
    {
        var ok = await _db.Users.AnyAsync(u =>
            u.Id == supportId && u.Role == UserRole.Support && u.Status == AccountStatus.Active);
        if (!ok)
            throw new RefundException(RefundError.Forbidden, "Only an active support employee can review refund requests.");
    }
}