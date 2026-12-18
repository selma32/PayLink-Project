using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Data;
using PayLink.Api.Notifications;
using Testcontainers.PostgreSql;

namespace PayLink.Tests.Notifications;

public class NotificationQueryServiceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:16-alpine").Build();
    private AppDbContext _db = null!;
    private NotificationQueryService _service = null!;
    private Guid _userId;

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_pg.GetConnectionString()).Options;
        _db = new AppDbContext(options);
        await _db.Database.EnsureCreatedAsync();
        _service = new NotificationQueryService(_db);

        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = "Customer",
            Phone = "01012345678",
            PasswordHash = "x",
            Role = UserRole.Customer,
            VerificationLevel = VerificationLevel.Basic,
            Status = AccountStatus.Active,
            CreatedAt = DateTime.UtcNow
        };
        _userId = user.Id;
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _pg.DisposeAsync();
    }

    private async Task AddAsync(NotificationStatus status, DateTime createdAt)
    {
        _db.Notifications.Add(new Notification
        {
            Id = Guid.NewGuid(),
            UserId = _userId,
            TemplateCode = NotificationTemplate.PaymentCompleted,
            Channel = NotificationChannel.Sms,
            Content = "Your payment was completed.",
            Status = status,
            AttemptCount = status == NotificationStatus.Undelivered ? 4 : 1,
            LastError = status == NotificationStatus.Undelivered ? "The provider did not accept the message." : null,
            CreatedAt = createdAt
        });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Filtering_by_Undelivered_returns_only_undelivered_notifications()
    {
        await AddAsync(NotificationStatus.Delivered, DateTime.UtcNow.AddMinutes(-3));
        await AddAsync(NotificationStatus.Undelivered, DateTime.UtcNow.AddMinutes(-2));
        await AddAsync(NotificationStatus.Pending, DateTime.UtcNow.AddMinutes(-1));

        var result = await _service.ListAsync(NotificationStatus.Undelivered);

        var only = Assert.Single(result);
        Assert.Equal(NotificationStatus.Undelivered, only.Status);
        Assert.Equal(4, only.AttemptCount);
        Assert.NotNull(only.LastError);
    }

    [Fact]
    public async Task Without_a_filter_every_notification_is_returned()
    {
        await AddAsync(NotificationStatus.Delivered, DateTime.UtcNow.AddMinutes(-3));
        await AddAsync(NotificationStatus.Undelivered, DateTime.UtcNow.AddMinutes(-2));

        var result = await _service.ListAsync(null);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public async Task The_newest_notification_comes_first()
    {
        await AddAsync(NotificationStatus.Undelivered, DateTime.UtcNow.AddMinutes(-10));
        await AddAsync(NotificationStatus.Undelivered, DateTime.UtcNow.AddMinutes(-1));

        var result = await _service.ListAsync(NotificationStatus.Undelivered);

        Assert.True(result[0].CreatedAt > result[1].CreatedAt);
    }

    [Fact]
    public async Task Take_limits_how_many_rows_come_back()
    {
        for (var i = 0; i < 3; i++)
            await AddAsync(NotificationStatus.Undelivered, DateTime.UtcNow.AddMinutes(-i));

        var result = await _service.ListAsync(NotificationStatus.Undelivered, take: 2);

        Assert.Equal(2, result.Count);
    }
}