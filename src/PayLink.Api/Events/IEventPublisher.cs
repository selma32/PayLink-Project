namespace PayLink.Api.Events;

public interface IEventPublisher
{
    void Publish(PaymentEvent paymentEvent);
}