namespace PayLink.Payments;

public class PaymentService
{
    private readonly IPaymentRepository _repository;

    public PaymentService(IPaymentRepository repository) => _repository = repository;

    public Payment CreatePayment(PaymentRequest request)
{
    var existing = _repository.FindByKey(request.CustomerId, request.IdempotencyKey);
    if (existing is not null)
        return existing;

    var payment = new Payment
    {
        Reference = $"P-{Guid.NewGuid():N}", // placeholder, the real format is agreed later
        CustomerId = request.CustomerId,
        ServiceId = request.ServiceId,
        BillAmount = request.BillAmount,
        IdempotencyKey = request.IdempotencyKey
    };
    _repository.Add(payment);
    return payment;
}
}