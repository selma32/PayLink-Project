using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Data;
using PayLink.Api.Payments;

namespace PayLink.Tests;

[Collection("Database")]
[Trait("Category", "Integration")]
public class TopupServiceTests : IAsyncLifetime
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
    public async Task The_same_request_twice_credits_the_wallet_once()
    {
        var (customer, wallet) = await NewCustomerAsync();

        var first = await CardTopupAsync(customer, 100m, "k1");
        var second = await CardTopupAsync(customer, 100m, "k1");

        Assert.Equal(first.TopupId, second.TopupId);
        Assert.Equal(100m, await AvailableAsync(wallet));
    }

    [Fact]
    public async Task The_same_key_with_a_different_amount_is_a_conflict()
    {
        var (customer, _) = await NewCustomerAsync();
        await CardTopupAsync(customer, 100m, "k1");

        await Assert.ThrowsAsync<IdempotencyConflictException>(() => CardTopupAsync(customer, 200m, "k1"));
    }

    [Fact]
    public async Task A_declined_card_changes_no_balance()
    {
        var (customer, wallet) = await NewCustomerAsync();

        var result = await CardTopupAsync(customer, 100m, "k1", "4000000000000002");

        Assert.Equal(TopupStatus.Declined, result.Status);
        Assert.Equal(0m, await AvailableAsync(wallet));
    }

    [Fact]
    public async Task An_amount_below_the_minimum_is_refused()
    {
        var (customer, wallet) = await NewCustomerAsync();

        await Assert.ThrowsAsync<TopupValidationException>(() => CardTopupAsync(customer, 5m, "k1"));
        Assert.Equal(0m, await AvailableAsync(wallet));
    }

    [Fact]
    public async Task The_daily_limit_is_enforced()
    {
        var (customer, wallet) = await NewCustomerAsync();
        await CardTopupAsync(customer, 30000m, "k1");

        await Assert.ThrowsAsync<TopupValidationException>(() => CardTopupAsync(customer, 10m, "k2"));
        Assert.Equal(30000m, await AvailableAsync(wallet));
    }

    [Fact]
    public async Task An_agent_cash_top_up_credits_the_customer()
    {
        var (customer, wallet) = await NewCustomerAsync();
        var agent = await NewUserAsync(UserRole.Agent);

        await using var db = NewContext();
        var result = await new TopupService(db, new AuditWriter(db)).TopUpAsync(
            new TopupRequest(customer, TopupSourceType.AgentCash, 200m, "k1", agent));

        Assert.Equal(TopupStatus.Success, result.Status);
        Assert.Equal(200m, await AvailableAsync(wallet));
    }

    // ---------- helpers ----------

    private static async Task<TopupResult> CardTopupAsync(Guid customerId, decimal amount, string key,
        string card = "4242424242424242")
    {
        await using var db = NewContext();
        return await new TopupService(db, new AuditWriter(db)).TopUpAsync(
            new TopupRequest(customerId, TopupSourceType.SimulatedCard, amount, key, null, card));
    }

    private static async Task<Guid> NewUserAsync(UserRole role)
    {
        await using var db = NewContext();
        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = "Test",
            Phone = "01" + Random.Shared.NextInt64(100000000, 999999999),
            PasswordHash = "x",
            Role = role,
            VerificationLevel = VerificationLevel.Basic,
            Status = AccountStatus.Active
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private static async Task<(Guid CustomerId, Guid WalletId)> NewCustomerAsync()
    {
        var customerId = await NewUserAsync(UserRole.Customer);
        await using var db = NewContext();
        var wallet = new Wallet { Id = Guid.NewGuid(), UserId = customerId, WalletType = WalletType.Customer, Currency = "EGP" };
        db.Wallets.Add(wallet);
        await db.SaveChangesAsync();
        return (customerId, wallet.Id);
    }

    private static async Task<decimal> AvailableAsync(Guid walletId)
    {
        await using var db = NewContext();
        var entries = await db.LedgerEntries.AsNoTracking().Where(e => e.WalletId == walletId).ToListAsync();
        return new WalletBalanceCalculator().Calculate(walletId, entries).Available;
    }
}