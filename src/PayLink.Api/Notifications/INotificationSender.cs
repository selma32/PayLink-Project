namespace PayLink.Api.Notifications;

public interface INotificationSender
{
    NotificationChannel Channel { get; }

    // true means the provider accepted the message
    bool Send(string recipient, string content);
}