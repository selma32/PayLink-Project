using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Data;

namespace PayLink.Tests;

[Collection("Database")]
[Trait("Category", "Integration")]
public class WalletQueryServiceTests : IAsyncLifetime
{
    private static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("PAYLINK_TEST_CONNECTION")
        ?? "Host=localhost;Port=5432;Database=paylink_test;Username=paylink;Password=paylink_dev";

    private static AppDbContext NewContext()
        => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options);

    public async Task InitializeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task The_balance_separates_available_and_held_money()
    {
        var (customer, wallet) = await NewCustomerAsync();
        await AddEntriesAsync(wallet,
            (LedgerEntryType.TopUp, BalanceBucket.Available, 500m, 30),
            (LedgerEntryType.Hold, BalanceBucket.Available, -352.50m, 20),
            (LedgerEntryType.Hold, BalanceBucket.Held, 352.50m, 10));

        await using var db = NewContext();
        var summary = await new WalletQueryService(db).GetSummaryAsync(customer);

        Assert.NotNull(summary);
        Assert.Equal(147.50m, summary!.Available);
        Assert.Equal(352.50m, summary.Held);       // the held money is not in the available balance
    }

    [Fact]
    public async Task A_new_wallet_has_zero_balances_and_an_empty_history()
    {
        var (customer, _) = await NewCustomerAsync();

        await using var db = NewContext();
        var service = new WalletQueryService(db);
        var summary = await service.GetSummaryAsync(customer);
        var history = await service.GetHistoryAsync(customer);

        Assert.Equal(0m, summary!.Available);
        Assert.Equal(0m, summary.Held);
        Assert.Empty(history);                      // an empty list, not an error
    }

    [Fact]
    public async Task The_history_is_newest_first()
    {
        var (customer, wallet) = await NewCustomerAsync();
        await AddEntriesAsync(wallet,
            (LedgerEntryType.TopUp, BalanceBucket.Available, 500m, 30),
            (LedgerEntryType.Hold, BalanceBucket.Available, -100m, 20),
            (LedgerEntryType.Hold, BalanceBucket.Held, 100m, 10));

        await using var db = NewContext();
        var history = await new WalletQueryService(db).GetHistoryAsync(customer);

        Assert.Equal(new[] { 100m, -100m, 500m }, history.Select(h => h.Amount).ToArray());
        Assert.Equal("TopUp", history[2].Type);
    }

    [Fact]
    public async Task A_customer_without_a_wallet_has_no_summary()
    {
        await using var db = NewContext();

        Assert.Null(await new WalletQueryService(db).GetSummaryAsync(Guid.NewGuid()));
    }

    // ---------- helpers ----------

    private static async Task<(Guid CustomerId, Guid WalletId)> NewCustomerAsync()
    {
        await using var db = NewContext();
        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = "Test",
            Phone = "01" + Random.Shared.NextInt64(100000000, 999999999),
            PasswordHash = "x",
            Role = UserRole.Customer,
            VerificationLevel = VerificationLevel.Basic,
            Status = AccountStatus.Active
        };
        var wallet = new Wallet { Id = Guid.NewGuid(), UserId = user.Id, WalletType = WalletType.Customer, Currency = "EGP" };
        db.AddRange(user, wallet);
        await db.SaveChangesAsync();
        return (user.Id, wallet.Id);
    }

    private static async Task AddEntriesAsync(Guid walletId,
        params (LedgerEntryType Type, BalanceBucket Bucket, decimal Amount, int MinutesAgo)[] rows)
    {
        await using var db = NewContext();
        foreach (var r in rows)
            db.LedgerEntries.Add(new LedgerEntry
            {
                TransactionId = Guid.NewGuid(),
                WalletId = walletId,
                EntryType = r.Type,
                Bucket = r.Bucket,
                Amount = r.Amount,
                CreatedAt = DateTime.UtcNow.AddMinutes(-r.MinutesAgo)
            });
        await db.SaveChangesAsync();
    }
}