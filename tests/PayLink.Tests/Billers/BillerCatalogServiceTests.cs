using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Api.Accounts;
using PayLink.Api.Billers;
using PayLink.Api.Data;
using Testcontainers.PostgreSql;
using Xunit;

namespace PayLink.Tests.Billers;

public class BillerCatalogServiceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:16-alpine").Build();
    private AppDbContext _db = null!;
    private BillerCatalogService _service = null!;
    private Guid _admin;

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_pg.GetConnectionString()).Options;
        _db = new AppDbContext(options);
        await _db.Database.EnsureCreatedAsync();

        var admin = new User
        {
            Id = Guid.NewGuid(),
            Name = "Test Admin",
            Phone = "01000000000",
            PasswordHash = "x",
            Role = UserRole.Admin,
            VerificationLevel = VerificationLevel.Verified,
            Status = AccountStatus.Active,
            CreatedAt = DateTime.UtcNow
        };
        _db.Users.Add(admin);
        await _db.SaveChangesAsync();
        _admin = admin.Id;

        _service = new BillerCatalogService(_db, Options.Create(new BillerCatalogOptions()));
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _pg.DisposeAsync();
    }

    private static string First<T>() where T : struct, Enum => Enum.GetNames<T>()[0];

    private static CreateBillerRequest Electro() =>
        new("ELECTROCO", "ElectroCo", First<BillerCategory>(), First<IntegrationType>(),
            "http://electroco", 10, "Onboarding");

    private static CreateServiceRequest ServiceReq(decimal min = 5, decimal max = 10000) =>
        new("Electricity bill", min, max,
            [new InputFieldDto("meter_number", First<InputFieldType>(), true, 1)], "Add service");

    [Fact]
    public async Task CreateBiller_IsActive_AndAudited()
    {
        var b = await _service.CreateBillerAsync(Electro(), _admin);
        Assert.True(b.IsActive);
        Assert.Single(_db.AuditLogs.Where(a => a.Action == "CREATE_BILLER"));
    }

    [Fact]
    public async Task CreateBiller_DuplicateCode_Conflicts()
    {
        await _service.CreateBillerAsync(Electro(), _admin);
        await Assert.ThrowsAsync<CatalogConflictException>(
            () => _service.CreateBillerAsync(Electro(), _admin));
    }

    [Theory]
    [InlineData(4.99, 100)]
    [InlineData(5, 10000.01)]
    [InlineData(200, 100)]
    public async Task AddService_OutsideGlobalRange_IsRejected(decimal min, decimal max)
    {
        var b = await _service.CreateBillerAsync(Electro(), _admin);
        await Assert.ThrowsAsync<CatalogValidationException>(
            () => _service.AddServiceAsync(b.Id, ServiceReq(min, max), _admin));
    }

    [Fact]
    public async Task AddService_SavesFields()
    {
        var b = await _service.CreateBillerAsync(Electro(), _admin);
        var s = await _service.AddServiceAsync(b.Id, ServiceReq(), _admin);
        Assert.Single(_db.ServiceInputFields.Where(f => f.ServiceId == s.Id));
    }

    [Fact]
    public async Task DisableBiller_KeepsRow_AndCanBeReEnabled()
    {
        var b = await _service.CreateBillerAsync(Electro(), _admin);
        await _service.SetBillerActiveAsync(b.Id, new SetActiveRequest(false, "Outage"), _admin);
        Assert.False((await _db.Billers.FindAsync(b.Id))!.IsActive);
        await _service.SetBillerActiveAsync(b.Id, new SetActiveRequest(true, "Back"), _admin);
        Assert.True((await _db.Billers.FindAsync(b.Id))!.IsActive);
    }

    [Fact]
    public async Task EditService_AuditRecordsOldAndNewValues()
    {
        var b = await _service.CreateBillerAsync(Electro(), _admin);
        var s = await _service.AddServiceAsync(b.Id, ServiceReq(5, 1000), _admin);
        await _service.UpdateServiceAsync(s.Id, new UpdateServiceRequest("Electricity bill", 5, 2000,
            [new InputFieldDto("meter_number", First<InputFieldType>(), true, 1)], "Raise max"), _admin);
        var log = _db.AuditLogs.Single(a => a.Action == "EDIT_SERVICE");
        Assert.Contains("1000", log.OldValue);
        Assert.Contains("2000", log.NewValue);
    }

    [Fact]
    public async Task MissingReason_IsRejected()
    {
        var req = Electro() with { Reason = "" };
        await Assert.ThrowsAsync<CatalogValidationException>(
            () => _service.CreateBillerAsync(req, _admin));
    }

}