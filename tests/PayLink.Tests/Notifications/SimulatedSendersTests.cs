using Microsoft.Extensions.Logging.Abstractions;
using PayLink.Api.Notifications;

namespace PayLink.Tests.Notifications;

public class SimulatedSendersTests
{
    [Fact]
    public void The_sms_sender_uses_the_sms_channel_and_accepts_the_message()
    {
        var sender = new SmsSender(NullLogger<SmsSender>.Instance);

        Assert.Equal(NotificationChannel.Sms, sender.Channel);
        Assert.True(sender.Send("01012345678", "hello"));
    }

    [Fact]
    public void The_push_sender_uses_the_push_channel_and_accepts_the_message()
    {
        var sender = new PushSender(NullLogger<PushSender>.Instance);

        Assert.Equal(NotificationChannel.Push, sender.Channel);
        Assert.True(sender.Send("user-id", "hello"));
    }
}