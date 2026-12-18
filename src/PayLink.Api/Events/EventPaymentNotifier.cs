using PayLink.Api.Payments;

namespace PayLink.Api.Events;

// Publishes an event and returns at once, so a slow SMS provider can never slow down a payment.
public class EventPaymentNotifier(IEventPublisher publisher) : IPaymentNotifier
{
    public void PaymentCompleted(Payment payment)
        => publisher.Publish(new PaymentEvent(payment.Id, PaymentEventKind.Completed));

    public void PaymentFailed(Payment payment, string reason)
        => publisher.Publish(new PaymentEvent(payment.Id, PaymentEventKind.Failed));

    public void PaymentProcessing(Payment payment)
        => publisher.Publish(new PaymentEvent(payment.Id, PaymentEventKind.Processing));
}