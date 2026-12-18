using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Payments;

namespace PayLink.Api.Accounts;

public record WalletSummary(Guid WalletId, string Currency, decimal Available, decimal Held);

public record TransactionLine(DateTime CreatedAt, string Type, string Bucket, decimal Amount,
    string? PaymentReference, string Status);

public interface IWalletQueryService
{
    Task<WalletSummary?> GetSummaryAsync(Guid customerId);
    Task<IReadOnlyList<TransactionLine>> GetHistoryAsync(Guid customerId, int limit = 50);
}

public class WalletQueryService : IWalletQueryService
{
    private readonly AppDbContext _db;
    private readonly WalletBalanceCalculator _calculator = new();   // the class you built with TDD

    public WalletQueryService(AppDbContext db) => _db = db;

    public async Task<WalletSummary?> GetSummaryAsync(Guid customerId)
    {
        var wallet = await _db.Wallets.AsNoTracking()
            .Where(w => w.UserId == customerId && w.WalletType == WalletType.Customer)
            .Select(w => new { w.Id, w.Currency })
            .FirstOrDefaultAsync();
        if (wallet is null) return null;

        var entries = await _db.LedgerEntries.AsNoTracking()
            .Where(e => e.WalletId == wallet.Id).ToListAsync();
        var balance = _calculator.Calculate(wallet.Id, entries);   // never a stored number: always the sum of the ledger
        return new WalletSummary(wallet.Id, wallet.Currency, balance.Available, balance.Held);
    }

    public async Task<IReadOnlyList<TransactionLine>> GetHistoryAsync(Guid customerId, int limit = 50)
    {
        var walletId = await _db.Wallets.AsNoTracking()
            .Where(w => w.UserId == customerId && w.WalletType == WalletType.Customer)
            .Select(w => (Guid?)w.Id)
            .FirstOrDefaultAsync();
        if (walletId is null) return new List<TransactionLine>();

        var rows = await _db.LedgerEntries.AsNoTracking()
            .Where(e => e.WalletId == walletId)
            .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)   // newest first
            .Take(Math.Clamp(limit, 1, 200))
            .Select(e => new
            {
                e.CreatedAt,
                e.EntryType,
                e.Bucket,
                e.Amount,
                Reference = _db.Payments.Where(p => p.Id == e.PaymentId).Select(p => p.Reference).FirstOrDefault(),
                PaymentStatus = _db.Payments.Where(p => p.Id == e.PaymentId).Select(p => (PaymentState?)p.Status).FirstOrDefault(),
                TopupStatus = _db.Topups.Where(t => t.Id == e.TopupId).Select(t => (TopupStatus?)t.Status).FirstOrDefault()
            })
            .ToListAsync();

        // the text for enums is built here, in memory, after the database work is done
        return rows.Select(r => new TransactionLine(
            r.CreatedAt, r.EntryType.ToString(), r.Bucket.ToString(), r.Amount, r.Reference,
            r.PaymentStatus?.ToString() ?? r.TopupStatus?.ToString() ?? "Posted")).ToList();
    }
}