using PayLink.Payments;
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
}