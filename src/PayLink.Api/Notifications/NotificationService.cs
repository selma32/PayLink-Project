using PayLink.Api.Data;

namespace PayLink.Api.Notifications;

public class NotificationService(
    AppDbContext db, IEnumerable<INotificationSender> senders, NotificationRetryService retry)
{
    public Task<List<Notification>> NotifyPaymentAsync(Guid paymentId, NotificationTemplate template)
        => throw new NotImplementedException();
}