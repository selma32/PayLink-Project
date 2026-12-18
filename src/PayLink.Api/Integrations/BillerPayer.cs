using PayLink.Api.Payments;

namespace PayLink.Api.Integrations;

public class BillerPayer(IEnumerable<IBillerAdapter> adapters) : IBillerPayer
{
    public Task<BillerResult> PayAsync(string billerCode, string paymentReference,
        decimal amount, string billReference, CancellationToken cancellationToken = default)
    {
        var adapter = adapters.FirstOrDefault(a => a.BillerCode == billerCode)
            ?? throw new NotSupportedException($"No adapter registered for biller: {billerCode}");

        return adapter.PayAsync(paymentReference, billReference, amount, cancellationToken);
    }
}