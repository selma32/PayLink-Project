using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Data;

namespace PayLink.Tests;

[Collection("Database")]
[Trait("Category", "Integration")]
public class AccountBlockerTests : IAsyncLifetime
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
    public async Task Blocking_sets_the_account_blocked_for_the_given_time()
    {
        var customer = await NewUserAsync(UserRole.Customer);
        var before = DateTime.UtcNow;

        await BlockAsync(customer, TimeSpan.FromMinutes(10), "more than 5 payments in 60 seconds");

        var after = DateTime.UtcNow;
        var until = await BlockedUntilAsync(customer);
        Assert.NotNull(until);
        Assert.InRange(until!.Value, before.AddMinutes(10).AddSeconds(-1), after.AddMinutes(10).AddSeconds(1));
    }

    [Fact]
    public async Task The_block_is_audited_as_a_system_action_with_its_reason()
    {
        var customer = await NewUserAsync(UserRole.Customer);

        await BlockAsync(customer, TimeSpan.FromMinutes(10), "more than 5 payments in 60 seconds");

        await using var db = NewContext();
        var audit = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.EntityId == customer.ToString());
        Assert.Null(audit.ActorId);                                    // no person: the velocity rule did it
        Assert.Equal("VELOCITY_BLOCK", audit.Action);
        Assert.Equal("more than 5 payments in 60 seconds", audit.Reason);
    }

    [Fact]
    public async Task A_shorter_block_never_shortens_a_longer_one()
    {
        var customer = await NewUserAsync(UserRole.Customer);
        await BlockAsync(customer, TimeSpan.FromMinutes(30), "long block");
        var longBlock = await BlockedUntilAsync(customer);

        await BlockAsync(customer, TimeSpan.FromMinutes(10), "short block");

        Assert.Equal(longBlock, await BlockedUntilAsync(customer));
        Assert.Equal(1, await AuditCountAsync(customer));              // the ignored call wrote nothing
    }

    [Fact]
    public async Task A_longer_block_extends_a_shorter_one()
    {
        var customer = await NewUserAsync(UserRole.Customer);
        await BlockAsync(customer, TimeSpan.FromMinutes(10), "short block");
        var shortBlock = await BlockedUntilAsync(customer);

        await BlockAsync(customer, TimeSpan.FromMinutes(30), "long block");

        Assert.True(await BlockedUntilAsync(customer) > shortBlock);
        Assert.Equal(2, await AuditCountAsync(customer));
    }

    [Fact]
    public async Task The_velocity_block_does_not_change_the_account_status()
    {
        var customer = await NewUserAsync(UserRole.Customer);

        await BlockAsync(customer, TimeSpan.FromMinutes(10), "velocity");

        await using var db = NewContext();
        Assert.Equal(AccountStatus.Active,
            await db.Users.AsNoTracking().Where(u => u.Id == customer).Select(u => u.Status).SingleAsync());
    }

    [Fact]
    public async Task An_unknown_account_is_refused()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => BlockAsync(Guid.NewGuid(), TimeSpan.FromMinutes(10), "velocity"));
    }

    [Fact]
    public async Task Staff_accounts_cannot_be_blocked_this_way()
    {
        var admin = await NewUserAsync(UserRole.Admin);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => BlockAsync(admin, TimeSpan.FromMinutes(10), "velocity"));
        Assert.Null(await BlockedUntilAsync(admin));
    }

    [Fact]
    public async Task A_zero_duration_or_an_empty_reason_is_refused_and_changes_nothing()
    {
        var customer = await NewUserAsync(UserRole.Customer);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => BlockAsync(customer, TimeSpan.Zero, "velocity"));
        await Assert.ThrowsAsync<ArgumentException>(
            () => BlockAsync(customer, TimeSpan.FromMinutes(10), "  "));

        Assert.Null(await BlockedUntilAsync(customer));
        Assert.Equal(0, await AuditCountAsync(customer));
    }

    // ---------- helpers ----------

    private static async Task BlockAsync(Guid customerId, TimeSpan duration, string reason)
    {
        await using var db = NewContext();
        new AccountBlocker(db, new AuditWriter(db)).Block(customerId, duration, reason);
    }

    private static async Task<DateTime?> BlockedUntilAsync(Guid userId)
    {
        await using var db = NewContext();
        return await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.BlockedUntil).SingleAsync();
    }

    private static async Task<int> AuditCountAsync(Guid userId)
    {
        await using var db = NewContext();
        return await db.AuditLogs.AsNoTracking().CountAsync(a => a.EntityId == userId.ToString());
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
}