namespace PayLink.Api.Notifications;

public class NotificationRetryService(IReadOnlyList<TimeSpan>? delays = null, Action<TimeSpan>? wait = null)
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

            if (attempt < MaxRetries)
            {
                wait?.Invoke(attempt < (delays?.Count ?? 0) ? delays![attempt] : TimeSpan.Zero);
            }
        }

        return NotificationStatus.Undelivered;
    }
}