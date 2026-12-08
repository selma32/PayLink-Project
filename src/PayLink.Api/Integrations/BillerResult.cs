namespace PayLink.Integrations;

public enum BillerOutcome { Success, Timeout }
public record BillerResult(BillerOutcome Outcome);
