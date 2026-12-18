using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Billers;
using PayLink.Api.Data;
using PayLink.Api.Notifications;
using PayLink.Api.Payments;
using Testcontainers.PostgreSql;

namespace PayLink.Tests.Notifications;

public class NotificationServiceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:16-alpine").Build();
    private AppDbContext _db = null!;

    public async Task InitializeAsync()
    {
        await _pg.StartAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_pg.GetConnectionString()).Options;
        _db = new AppDbContext(options);
        await _db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _pg.DisposeAsync();
    }

    // A fake provider: 'outcome' decides, for the n-th call, whether the message is accepted.
    private sealed class FakeSender(NotificationChannel channel, Func<int, bool> outcome) : INotificationSender
    {
        public NotificationChannel Channel => channel;
        public int Calls { get; private set; }
        public List<(string Recipient, string Content)> Sent { get; } = [];

        public bool Send(string recipient, string content)
        {
            Calls++;
            Sent.Add((recipient, content));
            return outcome(Calls);
        }
    }

    private NotificationService NewService(params INotificationSender[] senders)
        => new(_db, senders, new NotificationRetryService());

    private record Setup(Guid PaymentId, Guid CustomerId, string Reference);

    private const string CustomerPhone = "01012345678";

    private async Task<Setup> ArrangeAsync(
        PaymentState status = PaymentState.Completed, string? failureReason = null)
    {
        var customer = new User
        {
            Id = Guid.NewGuid(),
            Name = "Customer",
            Phone = CustomerPhone,
            PasswordHash = "x",
            Role = UserRole.Customer,
            VerificationLevel = VerificationLevel.Basic,
            Status = AccountStatus.Active,
            CreatedAt = DateTime.UtcNow
        };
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
        var payment = new Payment
        {
            Reference = "P-" + Guid.NewGuid().ToString("N")[..12],
            CustomerId = customer.Id,
            ServiceId = service.Id,
            BillAmount = 100m,
            FeeAmount = 2.50m,
            TotalAmount = 102.50m,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            RequestHash = new string('a', 64),
            Status = status,
            FailureReason = failureReason
        };

        _db.AddRange(customer, biller, service, payment);
        await _db.SaveChangesAsync();

        return new Setup(payment.Id, customer.Id, payment.Reference);
    }

    [Fact]
    public async Task A_completed_payment_sends_an_sms_and_a_push_to_the_customer()
    {
        var s = await ArrangeAsync();
        var sms = new FakeSender(NotificationChannel.Sms, _ => true);
        var push = new FakeSender(NotificationChannel.Push, _ => true);

        var result = await NewService(sms, push).NotifyPaymentAsync(s.PaymentId, NotificationTemplate.PaymentCompleted);

        Assert.Equal(2, result.Count);
        Assert.All(result, n => Assert.Equal(NotificationStatus.Delivered, n.Status));
        Assert.All(result, n => Assert.Equal(1, n.AttemptCount));
        Assert.All(result, n => Assert.NotNull(n.DeliveredAt));
        Assert.Equal(CustomerPhone, Assert.Single(sms.Sent).Recipient);
        Assert.Equal(s.CustomerId.ToString(), Assert.Single(push.Sent).Recipient);
        Assert.Contains(s.Reference, sms.Sent[0].Content);
        Assert.Equal(2, await _db.Notifications.CountAsync());
    }

    [Fact]
    public async Task A_failed_payment_tells_the_customer_the_reason()
    {
        var s = await ArrangeAsync(PaymentState.Failed, "Biller refused the payment");
        var sms = new FakeSender(NotificationChannel.Sms, _ => true);
        var push = new FakeSender(NotificationChannel.Push, _ => true);

        await NewService(sms, push).NotifyPaymentAsync(s.PaymentId, NotificationTemplate.PaymentFailed);

        Assert.Contains("Biller refused the payment", sms.Sent[0].Content);
        Assert.All(await _db.Notifications.ToListAsync(), n => Assert.Equal(NotificationTemplate.PaymentFailed, n.TemplateCode));
    }

    [Fact]
    public async Task A_sender_that_keeps_failing_is_tried_four_times_then_marked_undelivered()
    {
        var s = await ArrangeAsync();
        var sms = new FakeSender(NotificationChannel.Sms, _ => false);
        var push = new FakeSender(NotificationChannel.Push, _ => true);

        var result = await NewService(sms, push).NotifyPaymentAsync(s.PaymentId, NotificationTemplate.PaymentCompleted);

        var smsRow = result.Single(n => n.Channel == NotificationChannel.Sms);
        Assert.Equal(NotificationStatus.Undelivered, smsRow.Status);
        Assert.Equal(4, smsRow.AttemptCount);          // 1 first send + 3 retries
        Assert.Equal(4, sms.Calls);
        Assert.NotNull(smsRow.LastError);
        Assert.Null(smsRow.DeliveredAt);

        var pushRow = result.Single(n => n.Channel == NotificationChannel.Push);
        Assert.Equal(NotificationStatus.Delivered, pushRow.Status);   // the other channel is not affected
    }

    [Fact]
    public async Task A_sender_that_works_on_the_third_try_is_delivered()
    {
        var s = await ArrangeAsync();
        var sms = new FakeSender(NotificationChannel.Sms, attempt => attempt == 3);
        var push = new FakeSender(NotificationChannel.Push, _ => true);

        var result = await NewService(sms, push).NotifyPaymentAsync(s.PaymentId, NotificationTemplate.PaymentCompleted);

        var smsRow = result.Single(n => n.Channel == NotificationChannel.Sms);
        Assert.Equal(NotificationStatus.Delivered, smsRow.Status);
        Assert.Equal(3, smsRow.AttemptCount);
        Assert.NotNull(smsRow.DeliveredAt);
    }

    [Fact]
    public async Task A_sender_that_throws_counts_as_a_failure_and_the_error_is_kept()
    {
        var s = await ArrangeAsync();
        var sms = new FakeSender(NotificationChannel.Sms, _ => throw new InvalidOperationException("provider down"));
        var push = new FakeSender(NotificationChannel.Push, _ => true);

        var result = await NewService(sms, push).NotifyPaymentAsync(s.PaymentId, NotificationTemplate.PaymentCompleted);

        var smsRow = result.Single(n => n.Channel == NotificationChannel.Sms);
        Assert.Equal(NotificationStatus.Undelivered, smsRow.Status);
        Assert.Contains("provider down", smsRow.LastError);
    }

    [Fact]
    public async Task An_undelivered_notification_never_changes_the_payment()
    {
        var s = await ArrangeAsync();
        var sms = new FakeSender(NotificationChannel.Sms, _ => false);
        var push = new FakeSender(NotificationChannel.Push, _ => false);

        await NewService(sms, push).NotifyPaymentAsync(s.PaymentId, NotificationTemplate.PaymentCompleted);

        var payment = await _db.Payments.AsNoTracking().SingleAsync();
        Assert.Equal(PaymentState.Completed, payment.Status);
    }

    [Fact]
    public async Task A_channel_without_a_sender_is_marked_undelivered()
    {
        var s = await ArrangeAsync();
        var sms = new FakeSender(NotificationChannel.Sms, _ => true);   // no push sender registered

        var result = await NewService(sms).NotifyPaymentAsync(s.PaymentId, NotificationTemplate.PaymentCompleted);

        var pushRow = result.Single(n => n.Channel == NotificationChannel.Push);
        Assert.Equal(NotificationStatus.Undelivered, pushRow.Status);
        Assert.NotNull(pushRow.LastError);
    }

    [Fact]
    public async Task An_unknown_payment_is_an_error()
        => await Assert.ThrowsAsync<InvalidOperationException>(
            () => NewService().NotifyPaymentAsync(Guid.NewGuid(), NotificationTemplate.PaymentCompleted));

        private static readonly TimeSpan[] Delays =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)];

    [Fact]
    public void SendWithRetry_WaitsBeforeEachRetry_ButNotAfterTheLastFailure()
    {
        var waits = new List<TimeSpan>();
        var service = new NotificationRetryService(Delays, waits.Add);

        var result = service.SendWithRetry(() => false);

        Assert.Equal(NotificationStatus.Undelivered, result);
        Assert.Equal(Delays, waits.ToArray());
    }

    [Fact]
    public void SendWithRetry_DoesNotWait_WhenTheFirstAttemptSucceeds()
    {
        var waits = new List<TimeSpan>();
        var service = new NotificationRetryService(Delays, waits.Add);

        var result = service.SendWithRetry(() => true);

        Assert.Equal(NotificationStatus.Delivered, result);
        Assert.Empty(waits);
    }

    [Fact]
    public void SendWithRetry_StopsWaiting_OnceARetrySucceeds()
    {
        var waits = new List<TimeSpan>();
        var service = new NotificationRetryService(Delays, waits.Add);
        var attempts = 0;

        var result = service.SendWithRetry(() => ++attempts == 3);

        Assert.Equal(NotificationStatus.Delivered, result);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)], waits.ToArray());
    }
}