using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Api.Accounts;
using PayLink.Api.Data;
using PayLink.Api.Fees;
using Testcontainers.PostgreSql;

namespace PayLink.Tests.Fees;

public class SettingsServiceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:16-alpine").Build();
    private AppDbContext _db = null!;
    private SettingsService _service = null!;

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_pg.GetConnectionString()).Options;
        _db = new AppDbContext(options);
        await _db.Database.EnsureCreatedAsync();

        _service = new SettingsService(_db, new AuditWriter(_db), Options.Create(new FeeSettings()));
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _pg.DisposeAsync();
    }

    private async Task<Guid> NewAdminAsync()
    {
        var admin = new User
        {
            Id = Guid.NewGuid(),
            Name = "Admin",
            Phone = "01" + Random.Shared.NextInt64(100000000, 999999999),
            PasswordHash = "x",
            Role = UserRole.Admin,
            VerificationLevel = VerificationLevel.Verified,
            Status = AccountStatus.Active,
            CreatedAt = DateTime.UtcNow
        };
        _db.Users.Add(admin);
        await _db.SaveChangesAsync();
        return admin.Id;
    }

    [Fact]
    public async Task Without_edits_the_values_come_from_configuration()
    {
        var all = await _service.GetAllAsync();

        Assert.Equal("2.50", all["fee.ElectricityWaterFixedFee"]);
        Assert.Equal("0.40", all["fee.AgentCommissionPercentage"]);
        Assert.Equal("5", all["limit.VelocityMaxPayments"]);
    }

    [Fact]
    public async Task An_edited_fee_is_used_by_the_calculator()
    {
        await _service.UpdateAsync("fee.ElectricityWaterFixedFee", "3.00", Guid.Empty, "Price review");

        var calculator = new FeeCalculator(_service.LoadFeeSettings());

        Assert.Equal(3.00m, calculator.CalculateFee("Electricity", 100m));
        Assert.Equal("3.00", (await _service.GetAllAsync())["fee.ElectricityWaterFixedFee"]);
    }

    [Fact]
    public async Task An_edited_limit_is_used_by_the_fraud_settings()
    {
        await _service.UpdateAsync("limit.DailyLimitBasic", "4000", Guid.Empty, "Lower the limit");

        Assert.Equal(4000m, _service.LoadFraudSettings().DailyLimitBasic);
        Assert.Equal(30_000m, _service.LoadFraudSettings().DailyLimitVerified);   // untouched
    }

    [Fact]
    public async Task An_edit_writes_one_audit_record_with_who_old_new_and_why()
    {
        var adminId = await NewAdminAsync();

        await _service.UpdateAsync("fee.ElectricityWaterFixedFee", "3.00", adminId, "Price review");

        var log = Assert.Single(_db.AuditLogs);
        Assert.Equal("EDIT_FEE", log.Action);
        Assert.Equal("fee.ElectricityWaterFixedFee", log.EntityId);
        Assert.Equal("2.50", log.OldValue);
        Assert.Equal("3.00", log.NewValue);
        Assert.Equal("Price review", log.Reason);
        Assert.Equal(adminId, log.ActorId);
        Assert.Equal(adminId, (await _db.SystemSettings.SingleAsync()).UpdatedBy);
    }

    [Fact]
    public async Task A_second_edit_updates_the_same_row_and_remembers_the_previous_value()
    {
        await _service.UpdateAsync("fee.ElectricityWaterFixedFee", "3.00", Guid.Empty, "First");
        await _service.UpdateAsync("fee.ElectricityWaterFixedFee", "3.50", Guid.Empty, "Second");

        Assert.Equal(1, await _db.SystemSettings.CountAsync());
        var last = _db.AuditLogs.OrderByDescending(a => a.Id).First();
        Assert.Equal("3.00", last.OldValue);
        Assert.Equal("3.50", last.NewValue);
    }

    [Fact]
    public async Task A_limit_edit_is_audited_as_a_limit()
    {
        await _service.UpdateAsync("limit.BlockMinutes", "20", Guid.Empty, "Longer block");

        Assert.Equal("EDIT_LIMIT", Assert.Single(_db.AuditLogs).Action);
    }

    [Fact]
    public async Task An_unknown_key_is_rejected()
        => await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _service.UpdateAsync("fee.Nothing", "1", Guid.Empty, "test"));

    [Theory]
    [InlineData("fee.ElectricityWaterFixedFee", "abc")]
    [InlineData("fee.ElectricityWaterFixedFee", "-1")]
    [InlineData("fee.AgentCommissionPercentage", "1.5")]
    [InlineData("limit.VelocityMaxPayments", "2.5")]
    [InlineData("limit.BlockMinutes", "0")]
    public async Task A_bad_value_is_rejected_and_nothing_is_saved(string key, string value)
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => _service.UpdateAsync(key, value, Guid.Empty, "test"));

        Assert.Empty(_db.SystemSettings);
        Assert.Empty(_db.AuditLogs);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_edit_without_a_reason_is_rejected(string reason)
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => _service.UpdateAsync("fee.ElectricityWaterFixedFee", "3.00", Guid.Empty, reason));

        Assert.Empty(_db.SystemSettings);
    }
}