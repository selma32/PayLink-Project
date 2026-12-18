namespace PayLink.Api.Integrations;

public enum BillerOutcome { Success, Timeout, Refused, Pending }
public record BillerResult(BillerOutcome Outcome, string? Reason = null);