using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Fees;
using PayLink.Api.Notifications;

namespace PayLink.Api.Events;

public class PaymentEventProcessor(
    NotificationService notifications, CommissionService commissions, AppDbContext db)
{
    // Safe to call twice for the same event: events can arrive more than once (ADR 2).
    public async Task HandleAsync(PaymentEvent paymentEvent)
    {
        var template = paymentEvent.Kind switch
        {
            PaymentEventKind.Completed => NotificationTemplate.PaymentCompleted,
            PaymentEventKind.Failed => NotificationTemplate.PaymentFailed,
            _ => NotificationTemplate.PaymentProcessing
        };

        // Money first. If the payment is not saved yet, this throws and the consumer tries again.
        if (paymentEvent.Kind == PaymentEventKind.Completed)
            await commissions.CreditAsync(paymentEvent.PaymentId);

        var alreadySent = await db.Notifications.AnyAsync(
            n => n.PaymentId == paymentEvent.PaymentId && n.TemplateCode == template);
        if (!alreadySent)
            await notifications.NotifyPaymentAsync(paymentEvent.PaymentId, template);
    }
}