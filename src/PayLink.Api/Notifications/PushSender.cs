namespace PayLink.Api.Notifications;

// A simulated provider: it writes the message to the log and accepts it.
public class PushSender(ILogger<PushSender> logger) : INotificationSender
{
    public NotificationChannel Channel => NotificationChannel.Push;

    public bool Send(string recipient, string content)
    {
        logger.LogInformation("Push to {Recipient}: {Content}", recipient, content);
        return true;
    }
}