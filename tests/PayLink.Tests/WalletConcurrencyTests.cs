using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Billers;
using PayLink.Api.Data;
using PayLink.Api.Payments;

namespace PayLink.Tests;

[Collection("Database")]
[Trait("Category", "Integration")]
public class WalletConcurrencyTests : IAsyncLifetime
{
    private static readonly string ConnectionString =
    Environment.GetEnvironmentVariable("PAYLINK_TEST_CONNECTION")
    ?? "Host=localhost;Port=5432;Database=paylink_test;Username=paylink;Password=paylink_dev";

    private static AppDbContext NewContext()
    => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql(ConnectionString).Options);

    // Build a fresh, empty test database from our real migrations.
    public async Task InitializeAsync()
    {
        var dbName = new Npgsql.NpgsqlConnectionStringBuilder(ConnectionString).Database;
        if (dbName is null || !dbName.EndsWith("paylink_test"))
            throw new InvalidOperationException(
                $"Refusing to delete database '{dbName}': the name must end with _test.");

        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;
    [Fact]
    public async Task Two_payments_at_the_same_moment_only_one_can_hold_the_money()
    {
        // 20 rounds, because a race does not always happen on the first try.
        for (var round = 1; round <= 20; round++)
        {

            var (walletId, paymentA, paymentB) = await ArrangeAsync();

            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var a = HoldWhenGateOpensAsync(gate.Task, walletId, paymentA);
            var b = HoldWhenGateOpensAsync(gate.Task, walletId, paymentB);
            gate.SetResult();                          // both start together
            var results = await Task.WhenAll(a, b);

            Assert.Equal(1, results.Count(r => r == HoldResult.Held));
            Assert.Equal(1, results.Count(r => r == HoldResult.InsufficientFunds));

            await using var check = NewContext();
            var entries = await check.LedgerEntries.AsNoTracking()
                .Where(e => e.WalletId == walletId).ToListAsync();
            var balance = new WalletBalanceCalculator().Calculate(walletId, entries);

            Assert.Equal(147.50m, balance.Available);  // 500 - 352.50
            Assert.Equal(352.50m, balance.Held);       // only one payment holds money
            Assert.True(balance.Available >= 0, "The balance must never go negative.");

        }


    }


    // Each payment uses its own DbContext, like two separate web requests.
    private static async Task<HoldResult> HoldWhenGateOpensAsync(
        Task gate,
        Guid walletId,
        Guid paymentId)
    {
        await using var db = NewContext();
        var service = new WalletService(db, new AuditWriter(db));
        await gate;
        return await service.HoldAsync(walletId, paymentId, 352.50m);
    }

    // A customer with 500 EGP, and two unpaid bills of 352.50 EGP each (more than the balance covers twice).
    private static async Task<(Guid WalletId, Guid PaymentA, Guid PaymentB)> ArrangeAsync()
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
        var biller = new Biller
        {
            Id = Guid.NewGuid(),
            Code = "T" + Guid.NewGuid().ToString("N")[..12],
            Name = "Test biller",
            Category = BillerCategory.Electricity,
            IntegrationType = IntegrationType.RestJson
        };
        var service = new BillerService
        {
            Id = Guid.NewGuid(),
            BillerId = biller.Id,
            Name = "Bill",
            MinAmount = 5m,
            MaxAmount = 10000m
        };
        var wallet = new Wallet
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            WalletType = WalletType.Customer,
            Currency = "EGP"
        };
        var paymentA = NewPayment(user.Id, service.Id);
        var paymentB = NewPayment(user.Id, service.Id);

        db.AddRange(user, biller, service, wallet, paymentA, paymentB);
        db.LedgerEntries.Add(new LedgerEntry
        {
            TransactionId = Guid.NewGuid(),
            WalletId = wallet.Id,
            EntryType = LedgerEntryType.TopUp,
            Bucket = BalanceBucket.Available,
            Amount = 500m
        });
        await db.SaveChangesAsync();

        return (wallet.Id, paymentA.Id, paymentB.Id);
    }

    private static Payment NewPayment(Guid customerId, Guid serviceId) => new()
    {
        Reference = "P-" + Guid.NewGuid().ToString("N")[..12],
        CustomerId = customerId,
        ServiceId = serviceId,
        BillAmount = 350m,
        FeeAmount = 2.50m,
        TotalAmount = 352.50m,
        IdempotencyKey = Guid.NewGuid().ToString("N"),
        RequestHash = new string('a', 64)
    };


}