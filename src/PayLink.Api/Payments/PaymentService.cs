namespace PayLink.Payments;

public class PaymentService
{
    private readonly IPaymentRepository _repository;

    public PaymentService(IPaymentRepository repository) => _repository = repository;

    public Payment CreatePayment(PaymentRequest request)
    {
        var existing = _repository.FindByKey(request.CustomerId, request.IdempotencyKey);
        return existing ?? CreateNew(request);
    }

    private Payment CreateNew(PaymentRequest request)
    {
        var payment = new Payment
        {
            Reference = NewReference(),
            CustomerId = request.CustomerId,
            ServiceId = request.ServiceId,
            BillAmount = request.BillAmount,
            IdempotencyKey = request.IdempotencyKey
        };
        _repository.Add(payment);
        return payment;
    }

    // Placeholder: the real reference format (for example P-1001)
    private static string NewReference() => $"P-{Guid.NewGuid():N}";
}