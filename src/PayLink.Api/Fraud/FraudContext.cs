namespace PayLink.Api.Fraud;

public record FraudContext(Guid CustomerId, decimal BillAmount);