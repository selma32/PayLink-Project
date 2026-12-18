using PayLink.Api.Events;
using PayLink.Api.Payments;

namespace PayLink.Tests.Events;

public class EventPublishingTests
{
    private sealed class FakePublisher : IEventPublisher
    {
        public List<PaymentEvent> Published { get; } = [];
        public void Publish(PaymentEvent paymentEvent) => Published.Add(paymentEvent);
    }

    private static Payment NewPayment() => new()
    {
        Reference = "P-1",
        CustomerId = Guid.NewGuid(),
        ServiceId = Guid.NewGuid(),
        IdempotencyKey = "key",
        RequestHash = new string('a', 64)
    };

    [Fact]
    public void The_bus_hands_a_published_event_to_its_reader()
    {
        var bus = new InProcessEventBus();
        var e = new PaymentEvent(Guid.NewGuid(), PaymentEventKind.Completed);

        bus.Publish(e);

        Assert.True(bus.Reader.TryRead(out var read));
        Assert.Equal(e, read);
    }

    [Fact]
    public void Completed_payment_publishes_a_completed_event()
    {
        var publisher = new FakePublisher();
        var payment = NewPayment();

        new EventPaymentNotifier(publisher).PaymentCompleted(payment);

        Assert.Equal(new PaymentEvent(payment.Id, PaymentEventKind.Completed), Assert.Single(publisher.Published));
    }

    [Fact]
    public void Failed_payment_publishes_a_failed_event()
    {
        var publisher = new FakePublisher();
        var payment = NewPayment();

        new EventPaymentNotifier(publisher).PaymentFailed(payment, "Biller refused");

        Assert.Equal(new PaymentEvent(payment.Id, PaymentEventKind.Failed), Assert.Single(publisher.Published));
    }

    [Fact]
    public void Processing_payment_publishes_a_processing_event()
    {
        var publisher = new FakePublisher();
        var payment = NewPayment();

        new EventPaymentNotifier(publisher).PaymentProcessing(payment);

        Assert.Equal(new PaymentEvent(payment.Id, PaymentEventKind.Processing), Assert.Single(publisher.Published));
    }
}