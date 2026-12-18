namespace PayLink.Api.Payments;

public interface IPaymentNotifier
{
    void PaymentCompleted(Payment payment);

    void PaymentFailed(Payment payment, string reason);

    void PaymentProcessing(Payment payment);
}