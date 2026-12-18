namespace PayLink.Api.Integrations;

public class TopUpNetAdapter(TopUpNetClient client) : IBillerAdapter
{
    public string BillerCode => "TOPUPNET";

    // TopUpNet has no bill inquiry: the customer chooses the amount, so there is nothing to ask.
    public Task<BillerResult> InquireAsync(string accountNumber, CancellationToken ct = default) =>
        Task.FromResult(new BillerResult(BillerOutcome.Success, Currency: "EGP"));

    // accountNumber is the phone number to top up. The result is Accepted, never Success:
    // the final answer arrives later through the callback endpoint (or a re-query).
    public Task<BillerResult> PayAsync(string paymentReference, string accountNumber,
        decimal amount, CancellationToken ct = default) =>
        client.PayAsync(paymentReference, accountNumber, amount, ct);

    public Task<BillerResult> RequeryAsync(string paymentReference, CancellationToken ct = default) =>
        client.RequeryAsync(paymentReference, ct);
}