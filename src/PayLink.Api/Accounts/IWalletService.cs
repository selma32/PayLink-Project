namespace PayLink.Api.Accounts;

public enum HoldResult { Held, InsufficientFunds }

public interface IWalletService
{
    Task<Guid> GetCustomerWalletIdAsync(Guid customerId);
    Task<HoldResult> HoldAsync(Guid walletId, Guid paymentId, decimal amount);
    Task ChargeAsync(Guid paymentId, Guid walletId, Guid billerId, decimal billAmount, decimal feeAmount);
    Task ReleaseAsync(Guid paymentId, Guid walletId, decimal amount);
}