using PayLink.Api.Data;
using PayLink.Api.Fees;
using PayLink.Api.Notifications;

namespace PayLink.Api.Events;

public class PaymentEventProcessor(
    NotificationService notifications, CommissionService commissions, AppDbContext db)
{
    public Task HandleAsync(PaymentEvent paymentEvent) => throw new NotImplementedException();
}