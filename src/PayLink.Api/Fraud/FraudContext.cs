namespace PayLink.Api.Fraud;

public record FraudContext(
    Guid CustomerId,
    decimal BillAmount,
    bool IsBlocked = false,
    bool IsVerified = false,
    decimal TodayTotal = 0m,        // already paid or in progress today, without this payment
    int RecentPaymentCount = 0);    // payments created in the last 60 seconds, including this one