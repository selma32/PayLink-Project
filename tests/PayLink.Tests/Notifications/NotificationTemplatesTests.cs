using PayLink.Api.Notifications;

namespace PayLink.Tests.Notifications;

public class NotificationTemplatesTests
{
    [Fact]
    public void Completed_message_has_the_reference_and_the_total()
    {
        var text = NotificationTemplates.Render(NotificationTemplate.PaymentCompleted, "P-1", 102.5m, null);

        Assert.Contains("P-1", text);
        Assert.Contains("102.50", text);
        Assert.Contains("completed", text);
    }

    [Fact]
    public void Failed_message_gives_the_reason_and_says_the_wallet_was_not_charged()
    {
        var text = NotificationTemplates.Render(
            NotificationTemplate.PaymentFailed, "P-1", 102.5m, "Biller refused the payment");

        Assert.Contains("Biller refused the payment", text);
        Assert.Contains("not charged", text);
    }

    [Fact]
    public void Failed_message_without_a_reason_says_the_reason_is_unknown()
    {
        var text = NotificationTemplates.Render(NotificationTemplate.PaymentFailed, "P-1", 50m, null);

        Assert.Contains("unknown reason", text);
    }

    [Fact]
    public void Processing_message_says_the_payment_is_being_processed()
    {
        var text = NotificationTemplates.Render(NotificationTemplate.PaymentProcessing, "P-1", 50m, null);

        Assert.Contains("being processed", text);
    }
}