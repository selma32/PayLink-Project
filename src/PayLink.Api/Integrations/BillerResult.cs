namespace PayLink.Api.Integrations;

public enum BillerOutcome { Success, Timeout, Failed }
public record BillerResult(
    BillerOutcome Outcome,
    decimal? Amount = null,
    string? Currency = null
);
