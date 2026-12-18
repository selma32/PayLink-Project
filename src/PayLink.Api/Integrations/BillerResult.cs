namespace PayLink.Api.Integrations;

public enum BillerOutcome { Success, Accepted, Refused, Timeout, Failed, NotFound }

public record BillerResult(
    BillerOutcome Outcome,
    decimal? Amount = null,
    string? Currency = null,
    string? BillerPaymentRef = null,
    string? Reason = null
);