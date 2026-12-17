namespace PayLink.Api.Fraud;

public class FraudSettings
{
    public decimal MinPayment { get; set; } = 5m;
    public decimal MaxPayment { get; set; } = 10_000m;
    public decimal DailyLimitBasic { get; set; } = 5_000m;
    public decimal DailyLimitVerified { get; set; } = 30_000m;
    public int VelocityMaxPayments { get; set; } = 5;
    public int BlockMinutes { get; set; } = 10;
}