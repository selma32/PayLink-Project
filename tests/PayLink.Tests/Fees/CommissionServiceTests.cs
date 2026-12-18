using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Billers;
using PayLink.Api.Data;
using PayLink.Api.Fees;
using PayLink.Api.Payments;
using Testcontainers.PostgreSql;

namespace PayLink.Tests.Fees;

public class CommissionServiceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:16-alpine").Build();
    private AppDbContext _db = null!;
    private CommissionService _service = null!;

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_pg.GetConnectionString()).Options;
        _db = new AppDbContext(options);
        await _db.Database.EnsureCreatedAsync();

        _service = new CommissionService(_db, new FeeCalculator(), new AuditWriter(_db));
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _pg.DisposeAsync();
    }

    private record Setup(Guid PaymentId, Guid AgentWalletId, Guid FeeWalletId);

    private static User NewUser(UserRole role) => new()
    {
        Id = Guid.NewGuid(),
        Name = "Test",
        Phone = "01" + Random.Shared.NextInt64(100000000, 999999999),
        PasswordHash = "x",
        Role = role,
        VerificationLevel = VerificationLevel.Basic,
        Status = AccountStatus.Active,
        CreatedAt = DateTime.UtcNow
    };

    // A payment of 100 EGP with the given fee, whose fee already sits in the FeeIncome wallet.
    private async Task<Setup> ArrangeAsync(
        PaymentState status = PaymentState.Completed, bool withAgent = true, decimal fee = 2.50m)
    {
        var customer = NewUser(UserRole.Customer);
        var agent = NewUser(UserRole.Agent);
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
        var agentWallet = new Wallet
        {
            Id = Guid.NewGuid(),
            UserId = agent.Id,
            WalletType = WalletType.Agent,
            Currency = "EGP"
        };
        var feeWallet = new Wallet
        {
            Id = Guid.NewGuid(),
            WalletType = WalletType.FeeIncome,
            Currency = "EGP"
        };
        var payment = new Payment
        {
            Reference = "P-" + Guid.NewGuid().ToString("N")[..12],
            CustomerId = customer.Id,
            AgentId = withAgent ? agent.Id : null,
            ServiceId = service.Id,
            BillAmount = 100m,
            FeeAmount = fee,
            TotalAmount = 100m + fee,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            RequestHash = new string('a', 64),
            Status = status
        };

        _db.AddRange(customer, agent, biller, service, agentWallet, feeWallet, payment);
        _db.LedgerEntries.Add(new LedgerEntry
        {
            TransactionId = Guid.NewGuid(),
            WalletId = feeWallet.Id,
            PaymentId = payment.Id,
            EntryType = LedgerEntryType.Fee,
            Bucket = BalanceBucket.Available,
            Amount = fee
        });
        await _db.SaveChangesAsync();

        return new Setup(payment.Id, agentWallet.Id, feeWallet.Id);
    }

    private Task<decimal> AvailableAsync(Guid walletId)
        => _db.LedgerEntries
            .Where(e => e.WalletId == walletId && e.Bucket == BalanceBucket.Available)
            .SumAsync(e => e.Amount);

    [Fact]
    public async Task Completed_payment_credits_the_agent_40_percent_of_the_fee()
    {
        var s = await ArrangeAsync();   // fee 2.50

        var commission = await _service.CreditAsync(s.PaymentId);

        Assert.NotNull(commission);
        Assert.Equal(1.00m, commission!.Amount);
        Assert.Equal(0.40m, commission.Rate);
        Assert.Equal(1.00m, await AvailableAsync(s.AgentWalletId));
        Assert.Equal(1.50m, await AvailableAsync(s.FeeWalletId));   // 2.50 fee - 1.00 commission
    }

    [Fact]
    public async Task Commission_is_rounded_half_up_to_two_decimals()
    {
        var s = await ArrangeAsync(fee: 1.13m);   // 1.13 x 0.40 = 0.452

        var commission = await _service.CreditAsync(s.PaymentId);

        Assert.Equal(0.45m, commission!.Amount);
        Assert.Equal(0.45m, await AvailableAsync(s.AgentWalletId));
        Assert.Equal(0.68m, await AvailableAsync(s.FeeWalletId));
    }

    [Fact]
    public async Task Crediting_twice_pays_the_commission_once()
    {
        var s = await ArrangeAsync();

        await _service.CreditAsync(s.PaymentId);
        await _service.CreditAsync(s.PaymentId);

        Assert.Equal(1, await _db.Commissions.CountAsync());
        Assert.Equal(1.00m, await AvailableAsync(s.AgentWalletId));
    }

    [Theory]
    [InlineData(PaymentState.SentToBiller)]
    [InlineData(PaymentState.Failed)]
    [InlineData(PaymentState.Unknown)]
    [InlineData(PaymentState.Refunded)]
    public async Task Only_a_completed_payment_earns_a_commission(PaymentState status)
    {
        var s = await ArrangeAsync(status);

        var commission = await _service.CreditAsync(s.PaymentId);

        Assert.Null(commission);
        Assert.Empty(_db.Commissions);
        Assert.Equal(0m, await AvailableAsync(s.AgentWalletId));
    }

    [Fact]
    public async Task A_payment_without_an_agent_earns_no_commission()
    {
        var s = await ArrangeAsync(withAgent: false);

        Assert.Null(await _service.CreditAsync(s.PaymentId));
        Assert.Empty(_db.Commissions);
    }

    [Fact]
    public async Task A_zero_fee_payment_earns_no_commission()
    {
        var s = await ArrangeAsync(fee: 0m);   // for example a promotion period

        Assert.Null(await _service.CreditAsync(s.PaymentId));
        Assert.Empty(_db.Commissions);
    }

    [Fact]
    public async Task Crediting_writes_one_audit_record()
    {
        var s = await ArrangeAsync();

        await _service.CreditAsync(s.PaymentId);

        Assert.Single(_db.AuditLogs.Where(a => a.Action == "COMMISSION"));
    }

    [Fact]
    public async Task An_unknown_payment_is_an_error()
        => await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.CreditAsync(Guid.NewGuid()));
}