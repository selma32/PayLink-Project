namespace PayLink.Api.Integrations;

public interface IBillerAdapter
{
    string BillerCode { get; }
    Task<BillerResult> InquireAsync(string accountNumber, CancellationToken ct = default);
    Task<BillerResult> PayAsync(string paymentReference, string accountNumber, decimal amount, CancellationToken ct = default);
    Task<BillerResult> RequeryAsync(string paymentReference, CancellationToken ct = default);
}