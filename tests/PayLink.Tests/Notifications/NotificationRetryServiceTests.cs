using PayLink.Api.Notifications;

namespace PayLink.Tests;

public class NotificationRetryServiceTests
{
    [Fact]
    public void SendWithRetry_WhenAllAttemptsFail_MarksNotificationUndelivered()
    {
        var service = new NotificationRetryService();
        var attempts = 0;

        var result = service.SendWithRetry(() =>
        {
            attempts++;
            return false;
        });

        Assert.Equal(NotificationStatus.Undelivered, result);
        Assert.Equal(4, attempts);
    }

    [Fact]
    public void SendWithRetry_WhenRetrySucceeds_MarksNotificationDelivered()
    {
        var service = new NotificationRetryService();
        var attempts = 0;

        var result = service.SendWithRetry(() =>
        {
            attempts++;
            return attempts == 2;
        });

        Assert.Equal(NotificationStatus.Delivered, result);
        Assert.Equal(2, attempts);
    }
}
