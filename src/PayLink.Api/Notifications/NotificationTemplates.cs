using System.Globalization;

namespace PayLink.Api.Notifications;

public static class NotificationTemplates
{
    public static string Render(NotificationTemplate template, string reference, decimal total, string? reason)
    {
        var amount = total.ToString("F2", CultureInfo.InvariantCulture);

        return template switch
        {
            NotificationTemplate.PaymentCompleted
                => $"Your payment {reference} of {amount} EGP was completed.",
            NotificationTemplate.PaymentFailed
                => $"Your payment {reference} of {amount} EGP failed: {reason ?? "unknown reason"}. Your wallet was not charged.",
            NotificationTemplate.PaymentProcessing
                => $"Your payment {reference} is being processed.",
            _ => throw new ArgumentOutOfRangeException(nameof(template))
        };
    }
}