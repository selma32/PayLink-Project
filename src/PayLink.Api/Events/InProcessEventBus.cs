using System.Threading.Channels;

namespace PayLink.Api.Events;

public class InProcessEventBus : IEventPublisher
{
    private readonly Channel<PaymentEvent> _channel = Channel.CreateUnbounded<PaymentEvent>();

    public ChannelReader<PaymentEvent> Reader => _channel.Reader;

    public void Publish(PaymentEvent paymentEvent) => _channel.Writer.TryWrite(paymentEvent);
}