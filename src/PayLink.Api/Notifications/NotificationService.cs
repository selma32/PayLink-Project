using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Notifications;

public class NotificationService(
    AppDbContext db, IEnumerable<INotificationSender> senders, NotificationRetryService retry)
{
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Sms, NotificationChannel.Push];

    // Tells the customer about a payment on every channel. It never changes the payment,
    // and a failed send never throws: it is saved as Undelivered.
    public async Task<List<Notification>> NotifyPaymentAsync(Guid paymentId, NotificationTemplate template)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == paymentId)
            ?? throw new InvalidOperationException($"Payment {paymentId} does not exist.");
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == payment.CustomerId);

        var content = NotificationTemplates.Render(template, payment.Reference, payment.TotalAmount, payment.FailureReason);

        var saved = new List<Notification>();
        foreach (var channel in Channels)
        {
            var notification = new Notification
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                PaymentId = paymentId,
                TemplateCode = template,
                Channel = channel,
                Content = content
            };

            var recipient = channel == NotificationChannel.Sms ? user.Phone : user.Id.ToString();
            Deliver(notification, senders.FirstOrDefault(s => s.Channel == channel), recipient);

            db.Notifications.Add(notification);
            saved.Add(notification);
        }

        await db.SaveChangesAsync();
        return saved;
    }

    private void Deliver(Notification notification, INotificationSender? sender, string recipient)
    {
        if (sender is null)
        {
            notification.Status = NotificationStatus.Undelivered;
            notification.LastError = "There is no sender for this channel.";
            return;
        }

        var attempts = 0;
        string? lastError = null;

        notification.Status = retry.SendWithRetry(() =>
        {
            attempts++;
            try
            {
                if (sender.Send(recipient, notification.Content)) return true;
                lastError = "The provider did not accept the message.";
                return false;
            }
            catch (Exception e)
            {
                lastError = e.Message;
                return false;
            }
        });

        notification.AttemptCount = attempts;
        if (notification.Status == NotificationStatus.Delivered)
            notification.DeliveredAt = DateTime.UtcNow;
        else
            notification.LastError = lastError is { Length: > 300 } ? lastError[..300] : lastError;
    }
}