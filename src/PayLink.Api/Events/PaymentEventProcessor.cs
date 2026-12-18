using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Fees;
using PayLink.Api.Notifications;

namespace PayLink.Api.Events;

public class PaymentEventProcessor(
    NotificationService notifications, CommissionService commissions, AppDbContext db)
{
    public async Task HandleAsync(PaymentEvent paymentEvent)
    {
        var template = TemplateFor(paymentEvent.Kind);

        if (paymentEvent.Kind == PaymentEventKind.Completed)
            await commissions.CreditAsync(paymentEvent.PaymentId);

        var alreadySent = await db.Notifications.AnyAsync(
            n => n.PaymentId == paymentEvent.PaymentId && n.TemplateCode == template);
        if (!alreadySent)
            await notifications.NotifyPaymentAsync(paymentEvent.PaymentId, template);
    }

    private static NotificationTemplate TemplateFor(PaymentEventKind kind) => kind switch
    {
        PaymentEventKind.Completed => NotificationTemplate.PaymentCompleted,
        PaymentEventKind.Failed => NotificationTemplate.PaymentFailed,
        _ => NotificationTemplate.PaymentProcessing
    };
}