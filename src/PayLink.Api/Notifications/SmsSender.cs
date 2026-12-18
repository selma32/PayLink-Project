namespace PayLink.Api.Notifications;

// A simulated provider: it writes the message to the log and accepts it.
public class SmsSender(ILogger<SmsSender> logger) : INotificationSender
{
    public NotificationChannel Channel => NotificationChannel.Sms;

    public bool Send(string recipient, string content)
    {
        logger.LogInformation("SMS to {Recipient}: {Content}", recipient, content);
        return true;
    }
}