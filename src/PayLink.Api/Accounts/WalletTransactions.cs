using Microsoft.EntityFrameworkCore;
using Npgsql;
using PayLink.Api.Data;

namespace PayLink.Api.Accounts;

public static class WalletTransactions
{
    private const int MaxAttempts = 5;

    // Runs 'work' in ONE database transaction, after locking the wallet by bumping its Version.
    // If another operation locked the wallet first, the whole thing is tried again.
    public static async Task<T> RunLockedAsync<T>(AppDbContext db, Guid walletId, Func<Task<T>> work)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                await using var tx = await db.Database.BeginTransactionAsync();

                var version = await db.Wallets.Where(w => w.Id == walletId)
                    .Select(w => w.Version).SingleAsync();
                var rows = await db.Wallets.Where(w => w.Id == walletId && w.Version == version)
                    .ExecuteUpdateAsync(s => s.SetProperty(w => w.Version, version + 1));
                if (rows != 1)
                {
                    await Task.Delay(Random.Shared.Next(5, 25));   // someone else locked it: wait a moment, try again
                    continue;
                }

                var result = await work();
                await db.SaveChangesAsync();                       // everything is saved together
                await tx.CommitAsync();
                return result;
            }
            catch (DbUpdateException ex) when (attempt < MaxAttempts
                && ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                db.ChangeTracker.Clear();                          // two operations created the same row at once: try again
            }
        }
        throw new InvalidOperationException("The wallet is busy, please try again.");
    }

    // The wallet that belongs to PayLink itself (fee income, external funding) or to a biller.
    public static async Task<Guid> GetOrCreateSystemWalletAsync(AppDbContext db, WalletType type, Guid? billerId)
    {
        var existing = await db.Wallets
            .Where(w => w.WalletType == type && w.BillerId == billerId && w.UserId == null)
            .Select(w => (Guid?)w.Id)
            .FirstOrDefaultAsync();
        if (existing is not null) return existing.Value;

        var wallet = new Wallet { Id = Guid.NewGuid(), WalletType = type, BillerId = billerId, Currency = "EGP" };
        db.Wallets.Add(wallet);
        return wallet.Id;
    }
}