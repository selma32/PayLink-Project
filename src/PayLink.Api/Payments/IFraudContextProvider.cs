using PayLink.Api.Fraud;

namespace PayLink.Api.Payments;

public interface IFraudContextProvider
{
    Task<FraudContext> GetAsync(
        Guid customerId,
        decimal billAmount,
        CancellationToken ct = default);
}