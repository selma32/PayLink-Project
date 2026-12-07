namespace PayLink.Payments;

public class PaymentService
{
    private readonly IPaymentRepository _repository;

    public PaymentService(IPaymentRepository repository) => _repository = repository;

    public Payment CreatePayment(PaymentRequest request)
        => throw new NotImplementedException();
}