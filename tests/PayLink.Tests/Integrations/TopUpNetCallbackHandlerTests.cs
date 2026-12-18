using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Billers;
using PayLink.Api.Data;
using PayLink.Api.Integrations;
using PayLink.Api.Payments;
using Testcontainers.PostgreSql;
using Xunit;

namespace PayLink.Tests.Integrations;

public class TopUpNetCallbackHandlerTests : IAsyncLifetime
{
    private class FakeWallet : IWalletService
    {
        public int Charges { get; private set; }
        public int Releases { get; private set; }

        public Task<Guid> GetCustomerWalletIdAsync(Guid customerId) => Task.FromResult(Guid.NewGuid());
        public Task<HoldResult> HoldAsync(Guid walletId, Guid paymentId, decimal amount) =>
            Task.FromResult(HoldResult.Held);

        public Task ChargeAsync(Guid paymentId, Guid walletId, Guid billerId, decimal billAmount, decimal feeAmount)
        {
            Charges++;
            return Task.CompletedTask;
        }

        public Task ReleaseAsync(Guid paymentId, Guid walletId, decimal amount)
        {
            Releases++;
            return Task.CompletedTask;
        }
    }

    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:16-alpine").Build();
    private readonly FakeWallet _wallet = new();
    private DbContextOptions<AppDbContext> _options = null!;
    private Guid _customerId;
    private Guid _serviceId;

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_pg.GetConnectionString()).Options;

        await using var db = NewDb();
        await db.Database.EnsureCreatedAsync();

        var customer = new User
        {
            Id = Guid.NewGuid(),
            Name = "Test Customer",
            Phone = "01000000001",
            PasswordHash = "x",
            Role = UserRole.Customer,
            VerificationLevel = VerificationLevel.Basic,
            Status = AccountStatus.Active
        };
        var biller = new Biller
        {
            Id = Guid.NewGuid(),
            Code = "TOPUPNET",
            Name = "TopUpNet",
            Category = BillerCategory.Mobile,
            IntegrationType = IntegrationType.AsyncRest
        };
        var service = new BillerService { Id = Guid.NewGuid(), BillerId = biller.Id, Name = "Mobile top-up", MinAmount = 10, MaxAmount = 1000 };
        db.AddRange(customer, biller, service);
        await db.SaveChangesAsync();

        _customerId = customer.Id;
        _serviceId = service.Id;
    }

    public async Task DisposeAsync() => await _pg.DisposeAsync();

    private AppDbContext NewDb() => new(_options);

    private async Task SeedPaymentAsync(PaymentState status, string reference = "P-1")
    {
        await using var db = NewDb();
        db.Payments.Add(new Payment
        {
            Reference = reference,
            CustomerId = _customerId,
            ServiceId = _serviceId,
            BillAmount = 100m,
            FeeAmount = 1.50m,
            TotalAmount = 101.50m,
            IdempotencyKey = "K-" + reference,
            RequestHash = "H",
            Status = status
        });
        await db.SaveChangesAsync();
    }

    private async Task<CallbackResult> SendAsync(string reference, string status)
    {
        await using var db = NewDb();
        return await new TopUpNetCallbackHandler(db, _wallet)
            .HandleAsync(new TopUpNetCallback(reference, "T-1", status));
    }

    private async Task<PaymentState> StatusOfAsync(string reference = "P-1")
    {
        await using var db = NewDb();
        return await db.Payments.AsNoTracking().Where(p => p.Reference == reference)
            .Select(p => p.Status).SingleAsync();
    }

    private async Task<InteractionOutcome[]> OutcomesAsync(string reference = "P-1")
    {
        await using var db = NewDb();
        return await db.BillerInteractions.AsNoTracking().Where(i => i.PaymentReference == reference)
            .OrderBy(i => i.Id).Select(i => i.Outcome).ToArrayAsync();
    }

    [Fact]
    public async Task Success_OnSentToBiller_CompletesAndChargesOnce()
    {
        await SeedPaymentAsync(PaymentState.SentToBiller);

        var result = await SendAsync("P-1", "SUCCESS");

        Assert.Equal(CallbackResult.Processed, result);
        Assert.Equal(PaymentState.Completed, await StatusOfAsync());
        Assert.Equal(1, _wallet.Charges);
        Assert.Equal([InteractionOutcome.Success], await OutcomesAsync());
    }

    [Fact]
    public async Task Success_OnUnknown_Completes()
    {
        await SeedPaymentAsync(PaymentState.Unknown);

        Assert.Equal(CallbackResult.Processed, await SendAsync("P-1", "SUCCESS"));
        Assert.Equal(PaymentState.Completed, await StatusOfAsync());
    }

    // Hard case 6
    [Fact]
    public async Task SecondSuccessCallback_IsIgnoredAndLogged()
    {
        await SeedPaymentAsync(PaymentState.SentToBiller);

        await SendAsync("P-1", "SUCCESS");
        var second = await SendAsync("P-1", "SUCCESS");

        Assert.Equal(CallbackResult.Duplicate, second);
        Assert.Equal(PaymentState.Completed, await StatusOfAsync());
        Assert.Equal(1, _wallet.Charges);
        Assert.Equal([InteractionOutcome.Success, InteractionOutcome.Duplicate], await OutcomesAsync());
    }

    [Fact]
    public async Task FailedAfterCompleted_IsAConflict_AndChangesNothing()
    {
        await SeedPaymentAsync(PaymentState.SentToBiller);

        await SendAsync("P-1", "SUCCESS");
        var second = await SendAsync("P-1", "FAILED");

        Assert.Equal(CallbackResult.Conflict, second);
        Assert.Equal(PaymentState.Completed, await StatusOfAsync());
        Assert.Equal(0, _wallet.Releases);
        Assert.Equal([InteractionOutcome.Success, InteractionOutcome.Conflict], await OutcomesAsync());
    }

    [Fact]
    public async Task Failed_ReleasesTheHold_AndEndsRefunded()
    {
        await SeedPaymentAsync(PaymentState.SentToBiller);

        var result = await SendAsync("P-1", "FAILED");

        Assert.Equal(CallbackResult.Processed, result);
        Assert.Equal(PaymentState.Refunded, await StatusOfAsync());
        Assert.Equal(1, _wallet.Releases);
        Assert.Equal(0, _wallet.Charges);
    }

    [Fact]
    public async Task SecondFailedCallback_IsIgnored()
    {
        await SeedPaymentAsync(PaymentState.SentToBiller);

        await SendAsync("P-1", "FAILED");
        var second = await SendAsync("P-1", "FAILED");

        Assert.Equal(CallbackResult.Duplicate, second);
        Assert.Equal(1, _wallet.Releases);
    }

    [Fact]
    public async Task Callback_BeforeTheRequestWasSent_IsEarly_AndIgnored()
    {
        await SeedPaymentAsync(PaymentState.FundsHeld);

        var result = await SendAsync("P-1", "SUCCESS");

        Assert.Equal(CallbackResult.Early, result);
        Assert.Equal(PaymentState.FundsHeld, await StatusOfAsync());
        Assert.Equal(0, _wallet.Charges);
        Assert.Equal([InteractionOutcome.Early], await OutcomesAsync());
    }

    [Fact]
    public async Task Callback_ForUnknownReference_IsNotFound_AndLogged()
    {
        var result = await SendAsync("P-404", "SUCCESS");

        Assert.Equal(CallbackResult.NotFound, result);
        Assert.Equal([InteractionOutcome.NotFound], await OutcomesAsync("P-404"));
    }

    [Fact]
    public async Task Completing_WritesAStatusHistoryRow()
    {
        await SeedPaymentAsync(PaymentState.SentToBiller);

        await SendAsync("P-1", "SUCCESS");

        await using var db = NewDb();
        var row = await db.PaymentStatusHistories.AsNoTracking().SingleAsync();
        Assert.Equal(PaymentState.SentToBiller, row.FromStatus);
        Assert.Equal(PaymentState.Completed, row.ToStatus);
        Assert.Equal("CALLBACK_SUCCESS", row.Event);
    }
}