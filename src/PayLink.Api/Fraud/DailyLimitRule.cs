namespace PayLink.Api.Fraud;

public class DailyLimitRule(FraudSettings settings) : FraudHandler
{
    protected override FraudResult Check(FraudContext context)
    {
        var limit = context.IsVerified ? settings.DailyLimitVerified : settings.DailyLimitBasic;

        return context.TodayTotal + context.BillAmount > limit
            ? FraudResult.Reject("Daily limit exceeded")
            : FraudResult.Pass();
    }
}