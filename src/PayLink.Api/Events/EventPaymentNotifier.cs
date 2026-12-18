using PayLink.Api.Payments;

namespace PayLink.Api.Events;

public class EventPaymentNotifier(IEventPublisher publisher) : IPaymentNotifier
{
    public void PaymentCompleted(Payment payment) => throw new NotImplementedException();
    public void PaymentFailed(Payment payment, string reason) => throw new NotImplementedException();
    public void PaymentProcessing(Payment payment) => throw new NotImplementedException();
}