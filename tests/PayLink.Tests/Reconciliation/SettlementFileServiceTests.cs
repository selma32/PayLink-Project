using Microsoft.EntityFrameworkCore;
using PayLink.Api.Billers;
using PayLink.Api.Data;
using PayLink.Api.Reconciliation;
using Testcontainers.PostgreSql;

namespace PayLink.Tests.Reconciliation;

public class SettlementFileServiceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg =
        new PostgreSqlBuilder("postgres:16-alpine").Build();

    private AppDbContext _db = null!;
    private SettlementFileService _service = null!;

    private static readonly DateOnly Day = new(2026, 12, 17);

    private const string TwoEntries = """
    {
        "entries": [
            { "paymentReference": "P-1", "amount": 100.00, "paidAt": "2026-12-17T10:00:00Z" },
            { "paymentReference": "P-2", "amount": 250.50, "paidAt": "2026-12-17T11:00:00Z" }
        ]
    }
    """;

    private static string OneEntry(string amount, string paidAt = "2026-12-17T10:00:00Z")
        => "{\"entries\":[{\"paymentReference\":\"P-1\",\"amount\":" + amount
           + ",\"paidAt\":\"" + paidAt + "\"}]}";

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_pg.GetConnectionString())
            .Options;

        _db = new AppDbContext(options);
        await _db.Database.EnsureCreatedAsync();

        _db.Billers.Add(new Biller { Id = Guid.NewGuid(), Code = "ELECTROCO", Name = "ElectroCo" });
        await _db.SaveChangesAsync();

        _service = new SettlementFileService(_db, new SettlementFileParser());
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _pg.DisposeAsync();
    }

    [Fact]
    public async Task Upload_SavesTheFileAndItsEntries()
    {
        var file = await _service.UploadAsync("ELECTROCO", Day, "e.json", TwoEntries);

        var saved = await _db.SettlementFiles.SingleAsync();
        Assert.Equal(file.Id, saved.Id);
        Assert.Equal(Day, saved.SettlementDate);
        Assert.Null(saved.ReconciledAt);
        Assert.Equal(2, await _db.SettlementEntries.CountAsync(e => e.SettlementFileId == file.Id));
    }

    [Fact]
    public async Task Upload_BillerCodeIgnoresCase()
    {
        var file = await _service.UploadAsync("electroco", Day, "e.json", TwoEntries);

        Assert.NotEqual(Guid.Empty, file.BillerId);
    }

    [Fact]
    public async Task Upload_UnknownBiller_IsRejected()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _service.UploadAsync("NOPE", Day, "e.json", TwoEntries));
    }

    [Fact]
    public async Task Upload_InvalidJson_IsRejectedAndNothingIsSaved()
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => _service.UploadAsync("ELECTROCO", Day, "e.json", "this is not json"));

        Assert.Empty(await _db.SettlementFiles.ToListAsync());
    }

    [Fact]
    public async Task Upload_SameReferenceTwice_IsRejected()
    {
        var json = """
        { "entries": [
            { "paymentReference": "P-1", "amount": 10.00, "paidAt": "2026-12-17T10:00:00Z" },
            { "paymentReference": "P-1", "amount": 10.00, "paidAt": "2026-12-17T10:05:00Z" } ] }
        """;

        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => _service.UploadAsync("ELECTROCO", Day, "e.json", json));

        Assert.Empty(await _db.SettlementFiles.ToListAsync());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("10.505")]
    public async Task Upload_InvalidAmount_IsRejected(string amount)
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => _service.UploadAsync("ELECTROCO", Day, "e.json", OneEntry(amount)));
    }

    [Fact]
    public async Task Upload_SecondFileForTheSameBillerAndDay_IsRejected()
    {
        await _service.UploadAsync("ELECTROCO", Day, "first.json", TwoEntries);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.UploadAsync("ELECTROCO", Day, "second.json", TwoEntries));

        Assert.Single(await _db.SettlementFiles.ToListAsync());
    }

    [Fact]
    public async Task Upload_PaidAtWithoutTimeZone_IsSavedAsUtc()
    {
        await _service.UploadAsync("ELECTROCO", Day, "e.json", OneEntry("10.00", "2026-12-17T10:00:00"));

        var entry = await _db.SettlementEntries.AsNoTracking().SingleAsync();
        Assert.Equal(new DateTime(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc), entry.PaidAt);
    }
}