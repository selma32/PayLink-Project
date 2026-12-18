using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Billers;
using PayLink.Api.Data;
using PayLink.Api.Payments;

namespace PayLink.Tests;

[Collection("Database")]
[Trait("Category", "Integration")]
public class PaymentSearchServiceTests : IAsyncLifetime
{
    private static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("PAYLINK_TEST_CONNECTION")
        ?? "Host=localhost;Port=5432;Database=paylink_test;Username=paylink;Password=paylink_dev";

    private static AppDbContext NewContext()
        => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options);

    public async Task InitializeAsync()
    {
        var dbName = new Npgsql.NpgsqlConnectionStringBuilder(ConnectionString).Database;
        if (dbName is null || !dbName.EndsWith("_test"))
            throw new InvalidOperationException($"Refusing to delete database '{dbName}': the name must end with _test.");

        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task A_payment_is_found_with_its_details_and_history_in_order()
    {
        var reference = await ArrangeFailedPaymentAsync();

        await using var db = NewContext();
        var details = await new PaymentSearchService(db).FindByReferenceAsync(reference);

        Assert.NotNull(details);
        Assert.Equal(PaymentState.Failed, details.Status);
        Assert.Equal("AquaCo refused: E12", details.FailureReason);
        Assert.Equal("Test biller", details.BillerName);
        Assert.Equal(352.50m, details.TotalAmount);
        Assert.Equal(new[] { "PAYMENT_CREATED", "BILLER_REFUSED" }, details.History.Select(h => h.Event));
    }

    [Fact]
    public async Task An_unknown_reference_returns_nothing()
    {
        await using var db = NewContext();

        var details = await new PaymentSearchService(db).FindByReferenceAsync("P-DOES-NOT-EXIST");

        Assert.Null(details);
    }

    private static async Task<string> ArrangeFailedPaymentAsync()
    {
        await using var db = NewContext();

        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = "Sara",
            Phone = "01012345678",
            PasswordHash = "x",
            Role = UserRole.Customer,
            VerificationLevel = VerificationLevel.Basic,
            Status = AccountStatus.Active
        };
        var biller = new Biller
        {
            Id = Guid.NewGuid(),
            Code = "TEST",
            Name = "Test biller",
            Category = BillerCategory.Water,
            IntegrationType = IntegrationType.SoapXml
        };
        var service = new BillerService
        {
            Id = Guid.NewGuid(),
            BillerId = biller.Id,
            Name = "Water bill",
            MinAmount = 5m,
            MaxAmount = 10000m
        };
        var payment = new Payment
        {
            Reference = "P-SEARCH-1",
            CustomerId = user.Id,
            ServiceId = service.Id,
            BillAmount = 350m,
            FeeAmount = 2.50m,
            TotalAmount = 352.50m,
            IdempotencyKey = "k1",
            RequestHash = new string('a', 64),
            Status = PaymentState.Failed,
            FailureReason = "AquaCo refused: E12"
        };
        var t0 = DateTime.UtcNow.AddMinutes(-5);

        db.AddRange(user, biller, service, payment);
        // saved in the wrong order on purpose, to prove the search sorts by time
        db.PaymentStatusHistories.AddRange(
            new PaymentStatusHistory { PaymentId = payment.Id, FromStatus = PaymentState.SentToBiller, ToStatus = PaymentState.Failed, Event = "BILLER_REFUSED", CreatedAt = t0.AddSeconds(5) },
            new PaymentStatusHistory { PaymentId = payment.Id, FromStatus = null, ToStatus = PaymentState.Initiated, Event = "PAYMENT_CREATED", CreatedAt = t0 });
        await db.SaveChangesAsync();

        return payment.Reference;
    }
}