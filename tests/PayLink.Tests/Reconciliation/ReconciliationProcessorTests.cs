using PayLink.Api.Billers;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using PayLink.Api.Data;
using PayLink.Api.Reconciliation;

namespace PayLink.Tests.Reconciliation;

public class ReconciliationProcessorTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg =
        new PostgreSqlBuilder("postgres:16-alpine").Build();

    private AppDbContext _db = null!;

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_pg.GetConnectionString())
            .Options;

        _db = new AppDbContext(options);

        await _db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _pg.DisposeAsync();
    }
    [Fact]
    public async Task ProcessAsync_WhenFileHasNoEntries_CompletesReconciliation()
    {
        // Arrange
        var biller = new Biller
        {
            Id = Guid.NewGuid(),
            Code = "TEST",
            Name = "Test Biller"
        };

        var settlementFile = new SettlementFile
        {
            Id = Guid.NewGuid(),
            BillerId = biller.Id,
            SettlementDate = new DateOnly(2026, 12, 17),
            FileName = "settlement.json"
        };

        _db.Billers.Add(biller);
        _db.SettlementFiles.Add(settlementFile);

        await _db.SaveChangesAsync();

        var service = new ReconciliationService();

        var processor = new ReconciliationProcessor(_db, service);

        // Act
        await processor.ProcessAsync(settlementFile.Id);

        // Assert
        var processedFile = await _db.SettlementFiles
            .FirstAsync(x => x.Id == settlementFile.Id);

        Assert.NotNull(processedFile.ReconciledAt);
        Assert.Equal(0, processedFile.MatchedCount);
        Assert.Equal(0, processedFile.DifferenceCount);
    }
    [Fact]
    public async Task ProcessAsync_WhenEntryHasNoMatchingPayment_SavesUnknownEntryDifference()
    {
        // Arrange
        var biller = new Biller
        {
            Id = Guid.NewGuid(),
            Code = "TEST",
            Name = "Test Biller"
        };

        var settlementFile = new SettlementFile
        {
            Id = Guid.NewGuid(),
            BillerId = biller.Id,
            SettlementDate = new DateOnly(2026, 12, 17),
            FileName = "settlement.json"
        };

        var entry = new SettlementEntry
        {
            Id = Guid.NewGuid(),
            SettlementFileId = settlementFile.Id,
            PaymentReference = "UNKNOWN-REF-123",
            Amount = 100m,
            PaidAt = new DateTime(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc)
        };

        _db.Billers.Add(biller);
        _db.SettlementFiles.Add(settlementFile);
        _db.SettlementEntries.Add(entry);

        await _db.SaveChangesAsync();

        var service = new ReconciliationService();
        var processor = new ReconciliationProcessor(_db, service);

        // Act
        await processor.ProcessAsync(settlementFile.Id);

        // Assert
        var difference = await _db.ReconciliationDifferences
            .SingleAsync();

        var processedFile = await _db.SettlementFiles
            .FirstAsync(x => x.Id == settlementFile.Id);

        Assert.Equal(DifferenceType.UnknownEntry, difference.DifferenceType);
        Assert.Null(difference.PaymentId);
        Assert.Equal(entry.Id, difference.SettlementEntryId);
        Assert.Equal(1, processedFile.DifferenceCount);
    }
}
