namespace PayLink.Api.Fraud;

public record FraudResult(bool Passed, string? Reason = null)
{
    public static FraudResult Pass() => new(true);
    public static FraudResult Reject(string reason) => new(false, reason);
}