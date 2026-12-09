using PayLink.Api.Payments;
using Xunit;

namespace PayLink.Tests.Payments;

public class PaymentServiceTests
{
    [Fact]
    public void Same_key_and_same_data_returns_the_original_payment()
    {
        var repository = new InMemoryPaymentRepository();
        var service = new PaymentService(repository);
        var request = new PaymentRequest(
            Guid.NewGuid(), Guid.NewGuid(), "K1", 350.00m, "METER-001");

        var first = service.CreatePayment(request);
        var second = service.CreatePayment(request);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, repository.Count);
    }

    [Fact]
    public void Same_key_with_different_amount_is_refused()
    => AssertConflict(request => request with { BillAmount = 400.00m });

    [Fact]
    public void Same_key_with_different_bill_reference_is_refused()
    => AssertConflict(request => request with { BillReference = "METER-002" });

    private static void AssertConflict(Func<PaymentRequest, PaymentRequest> change)
    {
        var repository = new InMemoryPaymentRepository();
        var service = new PaymentService(repository);
        var customerId = Guid.NewGuid();
        var original = new PaymentRequest(customerId, Guid.NewGuid(), "K1", 350.00m, "METER-001");
        service.CreatePayment(original);
        var error = Assert.Throws<IdempotencyConflictException>(
        () => service.CreatePayment(change(original)));
        Assert.Equal("Idempotency key already used with different data", error.Message);
        Assert.Equal(1, repository.Count);
        Assert.Equal(350.00m, repository.FindByKey(customerId, "K1")!.BillAmount);
    }
}