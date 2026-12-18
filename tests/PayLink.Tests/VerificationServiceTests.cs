using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Data;

namespace PayLink.Tests;

[Collection("Database")]
[Trait("Category", "Integration")]
public class VerificationServiceTests : IAsyncLifetime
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
    public async Task Approving_makes_the_customer_verified_and_is_audited()
    {
        var customer = await NewUserAsync(UserRole.Customer);
        var admin = await NewUserAsync(UserRole.Admin);
        var request = await RequestAsync(customer);

        await ReviewAsync(s => s.ApproveAsync(request.RequestId, admin, "documents checked"));

        await using var db = NewContext();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == customer);
        var saved = await db.VerificationRequests.AsNoTracking().SingleAsync(r => r.Id == request.RequestId);
        var audit = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.EntityId == request.RequestId.ToString());

        Assert.Equal(VerificationLevel.Verified, user.VerificationLevel);
        Assert.Equal(ReviewStatus.Approved, saved.Status);
        Assert.Equal(admin, saved.ReviewedBy);
        Assert.Equal(admin, audit.ActorId);                 // who
        Assert.Equal("documents checked", audit.Reason);    // why
    }

    [Fact]
    public async Task Rejecting_keeps_the_customer_basic_and_stores_the_reason()
    {
        var customer = await NewUserAsync(UserRole.Customer);
        var admin = await NewUserAsync(UserRole.Admin);
        var request = await RequestAsync(customer);

        await ReviewAsync(s => s.RejectAsync(request.RequestId, admin, "ID photo is unclear"));

        await using var db = NewContext();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == customer);
        var latest = await new VerificationService(db, new AuditWriter(db)).GetLatestAsync(customer);

        Assert.Equal(VerificationLevel.Basic, user.VerificationLevel);
        Assert.Equal(ReviewStatus.Rejected, latest!.Status);
        Assert.Equal("ID photo is unclear", latest.Reason);   // the customer can read the reason
    }

    [Fact]
    public async Task A_verified_customer_cannot_ask_again_and_no_request_is_created()
    {
        var customer = await NewUserAsync(UserRole.Customer, VerificationLevel.Verified);

        var ex = await Assert.ThrowsAsync<VerificationException>(() => RequestAsync(customer));

        Assert.Equal(VerificationError.AlreadyVerified, ex.Kind);
        await using var db = NewContext();
        Assert.False(await db.VerificationRequests.AnyAsync(r => r.UserId == customer));
    }

    [Fact]
    public async Task Asking_twice_returns_the_same_pending_request()
    {
        var customer = await NewUserAsync(UserRole.Customer);

        var first = await RequestAsync(customer);
        var second = await RequestAsync(customer);

        Assert.Equal(first.RequestId, second.RequestId);
    }

    [Fact]
    public async Task Only_an_admin_can_review()
    {
        var customer = await NewUserAsync(UserRole.Customer);
        var support = await NewUserAsync(UserRole.Support);
        var request = await RequestAsync(customer);

        var ex = await Assert.ThrowsAsync<VerificationException>(
            () => ReviewAsync(s => s.ApproveAsync(request.RequestId, support, "ok")));

        Assert.Equal(VerificationError.Forbidden, ex.Kind);
        await using var db = NewContext();
        Assert.Equal(VerificationLevel.Basic, (await db.Users.AsNoTracking().SingleAsync(u => u.Id == customer)).VerificationLevel);
    }

    [Fact]
    public async Task A_request_can_only_be_reviewed_once()
    {
        var customer = await NewUserAsync(UserRole.Customer);
        var admin = await NewUserAsync(UserRole.Admin);
        var request = await RequestAsync(customer);
        await ReviewAsync(s => s.ApproveAsync(request.RequestId, admin, "ok"));

        var ex = await Assert.ThrowsAsync<VerificationException>(
            () => ReviewAsync(s => s.RejectAsync(request.RequestId, admin, "changed my mind")));

        Assert.Equal(VerificationError.AlreadyReviewed, ex.Kind);
    }

    [Fact]
    public async Task A_review_without_a_reason_is_refused()
    {
        var customer = await NewUserAsync(UserRole.Customer);
        var admin = await NewUserAsync(UserRole.Admin);
        var request = await RequestAsync(customer);

        var ex = await Assert.ThrowsAsync<VerificationException>(
            () => ReviewAsync(s => s.RejectAsync(request.RequestId, admin, "  ")));

        Assert.Equal(VerificationError.Invalid, ex.Kind);
        await using var db = NewContext();
        Assert.Equal(ReviewStatus.Pending,
            (await db.VerificationRequests.AsNoTracking().SingleAsync(r => r.Id == request.RequestId)).Status);
    }

    // ---------- helpers ----------

    private static async Task<VerificationRequestInfo> RequestAsync(Guid customerId)
    {
        await using var db = NewContext();
        return await new VerificationService(db, new AuditWriter(db)).RequestAsync(customerId);
    }

    private static async Task ReviewAsync(Func<VerificationService, Task> action)
    {
        await using var db = NewContext();
        await action(new VerificationService(db, new AuditWriter(db)));
    }

    private static async Task<Guid> NewUserAsync(UserRole role, VerificationLevel level = VerificationLevel.Basic)
    {
        await using var db = NewContext();
        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = "Test",
            Phone = "01" + Random.Shared.NextInt64(100000000, 999999999),
            PasswordHash = "x",
            Role = role,
            VerificationLevel = level,
            Status = AccountStatus.Active
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }
}
