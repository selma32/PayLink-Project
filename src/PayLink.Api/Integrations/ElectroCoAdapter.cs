
namespace PayLink.Api.Integrations;

public class ElectroCoAdapter(ElectroCoClient client) : IBillerAdapter
{
    public string BillerCode => "ELECTROCO";

    public Task<BillerResult> InquireAsync(string accountNumber, CancellationToken ct = default) =>
        client.InquireAsync(accountNumber, ct);

    public Task<BillerResult> PayAsync(string paymentReference, string accountNumber,
        decimal amount, CancellationToken ct = default) =>
        client.PayAsync(paymentReference, accountNumber, amount, ct);

    public Task<BillerResult> RequeryAsync(string paymentReference, CancellationToken ct = default) =>
        client.RequeryAsync(paymentReference, ct);
}
