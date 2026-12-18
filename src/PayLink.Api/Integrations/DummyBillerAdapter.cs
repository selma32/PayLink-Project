namespace PayLink.Api.Integrations;

// Dummy biller used to prove hard case 8: it is added by this one file only.
// No HTTP client, no mock server, no change outside the Integrations folder.
public class DummyBillerAdapter : IBillerAdapter
{
    public string BillerCode => "DUMMYBILL";

    public Task<BillerResult> InquireAsync(string accountNumber, CancellationToken ct = default) =>
        Task.FromResult(string.IsNullOrWhiteSpace(accountNumber)
            ? new BillerResult(BillerOutcome.NotFound, Reason: "Bill not found")
            : new BillerResult(BillerOutcome.Success, 100m, "EGP"));

    public Task<BillerResult> PayAsync(string paymentReference, string accountNumber,
        decimal amount, CancellationToken ct = default) =>
        Task.FromResult(new BillerResult(BillerOutcome.Success, amount, "EGP", $"DUMMY-{paymentReference}"));

    public Task<BillerResult> RequeryAsync(string paymentReference, CancellationToken ct = default) =>
        Task.FromResult(new BillerResult(BillerOutcome.Success, Currency: "EGP", BillerPaymentRef: $"DUMMY-{paymentReference}"));
}