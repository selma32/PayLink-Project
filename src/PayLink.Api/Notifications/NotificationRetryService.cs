namespace PayLink.Api.Notifications;

public class NotificationRetryService
{
    private const int MaxRetries = 3;

    public NotificationStatus SendWithRetry(Func<bool> send)
    {
        for (int attempt = 0; attempt <= MaxRetries; attempt++)
        {
            if (send())
            {
                return NotificationStatus.Delivered;
            }
        }

        return NotificationStatus.Undelivered;
    }
}