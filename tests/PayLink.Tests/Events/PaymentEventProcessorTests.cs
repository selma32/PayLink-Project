using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Billers;
using PayLink.Api.Data;
using PayLink.Api.Events;
using PayLink.Api.Fees;
using PayLink.Api.Notifications;
using PayLink.Api.Payments;
using Testcontainers.PostgreSql;

namespace PayLink.Tests.Events;

public class PaymentEventProcessorTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:16-alpine").Build();
    private AppDbContext _db = null!;
    private PaymentEventProcessor _processor = null!;

    private sealed class AcceptingSender(NotificationChannel channel) : INotificationSender
    {
        public NotificationChannel Channel => channel;
        public bool Send(string recipient, string content) => true;
    }

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_pg.GetConnectionString()).Options;
        _db = new AppDbContext(options);
        await _db.Database.EnsureCreatedAsync();

        var notifications = new NotificationService(
            _db,
            [new AcceptingSender(NotificationChannel.Sms), new AcceptingSender(NotificationChannel.Push)],
            new NotificationRetryService());
        var commissions = new CommissionService(_db, new FeeCalculator(), new AuditWriter(_db));
        _processor = new PaymentEventProcessor(notifications, commissions, _db);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _pg.DisposeAsync();
    }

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

    // A payment made through an agent, with its fee already in the fee income wallet.
    private async Task<Guid> ArrangeAsync(PaymentState status)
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
        var agentWallet = new Wallet { Id = Guid.NewGuid(), UserId = agent.Id, WalletType = WalletType.Agent, Currency = "EGP" };
        var feeWallet = new Wallet { Id = Guid.NewGuid(), WalletType = WalletType.FeeIncome, Currency = "EGP" };
        var payment = new Payment
        {
            Reference = "P-" + Guid.NewGuid().ToString("N")[..12],
            CustomerId = customer.Id,
            AgentId = agent.Id,
            ServiceId = service.Id,
            BillAmount = 100m,
            FeeAmount = 2.50m,
            TotalAmount = 102.50m,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            RequestHash = new string('a', 64),
            Status = status,
            FailureReason = status == PaymentState.Failed ? "Biller refused the payment" : null
        };

        _db.AddRange(customer, agent, biller, service, agentWallet, feeWallet, payment);
        _db.LedgerEntries.Add(new LedgerEntry
        {
            TransactionId = Guid.NewGuid(),
            WalletId = feeWallet.Id,
            PaymentId = payment.Id,
            EntryType = LedgerEntryType.Fee,
            Bucket = BalanceBucket.Available,
            Amount = 2.50m
        });
        await _db.SaveChangesAsync();
        return payment.Id;
    }

    [Fact]
    public async Task A_completed_event_notifies_the_customer_and_pays_the_agent()
    {
        var id = await ArrangeAsync(PaymentState.Completed);

        await _processor.HandleAsync(new PaymentEvent(id, PaymentEventKind.Completed));

        var sent = await _db.Notifications.Where(n => n.PaymentId == id).ToListAsync();
        Assert.Equal(2, sent.Count);
        Assert.All(sent, n => Assert.Equal(NotificationTemplate.PaymentCompleted, n.TemplateCode));
        Assert.Equal(1, await _db.Commissions.CountAsync(c => c.PaymentId == id));
    }

    [Fact]
    public async Task A_failed_event_notifies_the_customer_and_pays_no_commission()
    {
        var id = await ArrangeAsync(PaymentState.Failed);

        await _processor.HandleAsync(new PaymentEvent(id, PaymentEventKind.Failed));

        var sent = await _db.Notifications.Where(n => n.PaymentId == id).ToListAsync();
        Assert.Equal(2, sent.Count);
        Assert.All(sent, n => Assert.Equal(NotificationTemplate.PaymentFailed, n.TemplateCode));
        Assert.Equal(0, await _db.Commissions.CountAsync());
    }

    [Fact]
    public async Task A_processing_event_sends_the_processing_message_only()
    {
        var id = await ArrangeAsync(PaymentState.Unknown);

        await _processor.HandleAsync(new PaymentEvent(id, PaymentEventKind.Processing));

        var sent = await _db.Notifications.Where(n => n.PaymentId == id).ToListAsync();
        Assert.All(sent, n => Assert.Equal(NotificationTemplate.PaymentProcessing, n.TemplateCode));
        Assert.Equal(0, await _db.Commissions.CountAsync());
    }

    [Fact]
    public async Task The_same_event_twice_notifies_once_and_pays_once()
    {
        var id = await ArrangeAsync(PaymentState.Completed);
        var e = new PaymentEvent(id, PaymentEventKind.Completed);

        await _processor.HandleAsync(e);
        await _processor.HandleAsync(e);

        Assert.Equal(2, await _db.Notifications.CountAsync(n => n.PaymentId == id));
        Assert.Equal(1, await _db.Commissions.CountAsync(c => c.PaymentId == id));
    }

    [Fact]
    public async Task An_event_for_a_payment_that_is_not_saved_yet_throws_so_it_can_be_retried()
    {
        var e = new PaymentEvent(Guid.NewGuid(), PaymentEventKind.Completed);

        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => _processor.HandleAsync(e));
    }
}