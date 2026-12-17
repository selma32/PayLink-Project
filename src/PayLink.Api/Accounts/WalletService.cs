using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PayLink.Api.Data;
using PayLink.Api.Payments;

namespace PayLink.Api.Accounts;

public class WalletService : IWalletService
{
    private const int MaxAttempts = 5;

    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly WalletBalanceCalculator _calculator = new();   // the class you built with TDD

    public WalletService(AppDbContext db, AuditWriter audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<Guid> GetCustomerWalletIdAsync(Guid customerId)
    {
        var id = await _db.Wallets
            .Where(w => w.UserId == customerId && w.WalletType == WalletType.Customer)
            .Select(w => (Guid?)w.Id)
            .FirstOrDefaultAsync();
        return id ?? throw new InvalidOperationException($"Customer {customerId} has no wallet.");
    }

    // Available -> Held. Two entries that add up to zero.
    public Task<HoldResult> HoldAsync(Guid walletId, Guid paymentId, decimal amount)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));

        return WithWalletLockAsync(walletId, async () =>
        {
            if (await HasEntryAsync(paymentId, LedgerEntryType.Hold))
                return HoldResult.Held;                              // second call: nothing changes

            var entries = await _db.LedgerEntries.AsNoTracking()
                .Where(e => e.WalletId == walletId).ToListAsync();
            if (_calculator.Calculate(walletId, entries).Available < amount)
                return HoldResult.InsufficientFunds;

            var txId = Guid.NewGuid();
            AddEntry(txId, walletId, paymentId, LedgerEntryType.Hold, BalanceBucket.Available, -amount);
            AddEntry(txId, walletId, paymentId, LedgerEntryType.Hold, BalanceBucket.Held, amount);
            await AddAuditAsync("HOLD", txId, paymentId, amount);
            return HoldResult.Held;
        });
    }

    // Held -> the biller gets the bill amount, PayLink gets the fee. Three entries that add up to zero.
    public Task ChargeAsync(Guid paymentId, Guid walletId, Guid billerId, decimal billAmount, decimal feeAmount)
        => WithWalletLockAsync(walletId, async () =>
        {
            if (await HasEntryAsync(paymentId, LedgerEntryType.Charge)) return true;   // second call: nothing changes
            if (await HasEntryAsync(paymentId, LedgerEntryType.Release))
                throw new InvalidOperationException("This payment was released, so it cannot be charged.");

            var total = billAmount + feeAmount;
            if (await HeldAmountAsync(paymentId) != total)
                throw new InvalidOperationException("The held amount does not match the amount to charge.");

            var billerWalletId = await GetOrCreateSystemWalletAsync(WalletType.BillerPayable, billerId);
            var feeWalletId = await GetOrCreateSystemWalletAsync(WalletType.FeeIncome, null);

            var txId = Guid.NewGuid();
            AddEntry(txId, walletId, paymentId, LedgerEntryType.Charge, BalanceBucket.Held, -total);
            AddEntry(txId, billerWalletId, paymentId, LedgerEntryType.Charge, BalanceBucket.Available, billAmount);
            AddEntry(txId, feeWalletId, paymentId, LedgerEntryType.Fee, BalanceBucket.Available, feeAmount);
            await AddAuditAsync("CHARGE", txId, paymentId, total);
            return true;
        });

    // Held -> Available again. Two entries that add up to zero.
    public Task ReleaseAsync(Guid paymentId, Guid walletId, decimal amount)
        => WithWalletLockAsync(walletId, async () =>
        {
            if (await HasEntryAsync(paymentId, LedgerEntryType.Release)) return true;  // second call: nothing changes
            if (await HasEntryAsync(paymentId, LedgerEntryType.Charge))
                throw new InvalidOperationException("This payment was charged, so it cannot be released.");
            if (await HeldAmountAsync(paymentId) != amount)
                throw new InvalidOperationException("The held amount does not match the amount to release.");

            var txId = Guid.NewGuid();
            AddEntry(txId, walletId, paymentId, LedgerEntryType.Release, BalanceBucket.Held, -amount);
            AddEntry(txId, walletId, paymentId, LedgerEntryType.Release, BalanceBucket.Available, amount);
            await AddAuditAsync("RELEASE", txId, paymentId, amount);
            return true;
        });

    // ---------- helpers ----------

    // Runs 'work' in ONE database transaction, after locking the wallet by bumping its Version.
    // If another operation locked the wallet first, the whole thing is tried again.
    private async Task<T> WithWalletLockAsync<T>(Guid walletId, Func<Task<T>> work)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                await using var tx = await _db.Database.BeginTransactionAsync();

                var version = await _db.Wallets.Where(w => w.Id == walletId)
                    .Select(w => w.Version).SingleAsync();
                var rows = await _db.Wallets.Where(w => w.Id == walletId && w.Version == version)
                    .ExecuteUpdateAsync(s => s.SetProperty(w => w.Version, version + 1));
                if (rows != 1) continue;                  // someone else locked it first: try again

                var result = await work();
                await _db.SaveChangesAsync();             // ledger entries + audit row saved together
                await tx.CommitAsync();
                return result;
            }
            catch (DbUpdateException ex) when (attempt < MaxAttempts
                && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // two operations created the same system wallet at once: try again, it exists now
                _db.ChangeTracker.Clear();
            }
        }
        throw new InvalidOperationException("The wallet is busy, please try again.");
    }

    private Task<bool> HasEntryAsync(Guid paymentId, LedgerEntryType type)
        => _db.LedgerEntries.AnyAsync(e => e.PaymentId == paymentId && e.EntryType == type);

    private Task<decimal> HeldAmountAsync(Guid paymentId)
        => _db.LedgerEntries
            .Where(e => e.PaymentId == paymentId && e.EntryType == LedgerEntryType.Hold && e.Bucket == BalanceBucket.Held)
            .SumAsync(e => e.Amount);

    private void AddEntry(Guid transactionId, Guid walletId, Guid paymentId,
        LedgerEntryType type, BalanceBucket bucket, decimal amount)
        => _db.LedgerEntries.Add(new LedgerEntry
        {
            TransactionId = transactionId,
            WalletId = walletId,
            PaymentId = paymentId,
            EntryType = type,
            Bucket = bucket,
            Amount = amount
        });

    private async Task<Guid> GetOrCreateSystemWalletAsync(WalletType type, Guid? billerId)
    {
        var existing = await _db.Wallets
            .Where(w => w.WalletType == type && w.BillerId == billerId && w.UserId == null)
            .Select(w => (Guid?)w.Id)
            .FirstOrDefaultAsync();
        if (existing is not null) return existing.Value;

        var wallet = new Wallet { Id = Guid.NewGuid(), WalletType = type, BillerId = billerId, Currency = "EGP" };
        _db.Wallets.Add(wallet);
        return wallet.Id;
    }

    // One audit row per ledger transaction (not per entry). Actor is empty: a system operation.
    private async Task AddAuditAsync(string action, Guid transactionId, Guid paymentId, decimal amount)
    {
        var reference = await _db.Payments.Where(p => p.Id == paymentId)
            .Select(p => p.Reference).FirstAsync();
        var text = amount.ToString("F2", CultureInfo.InvariantCulture);
        _audit.Add(null, action, "LedgerTransaction", transactionId.ToString(),
            $"{action} of {text} EGP for payment {reference}",
            newValue: text, paymentReference: reference);
    }
}