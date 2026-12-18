using PayLink.Api.Accounts;
namespace PayLink.Api.Fraud;


public static class FraudChainBuilder
{
    public static FraudHandler Build(FraudSettings settings, IAccountBlocker blocker)
    {
        var first = new BlockedAccountRule();
        first.SetNext(new VelocityRule(settings, blocker))
             .SetNext(new SingleAmountRule(settings))
             .SetNext(new DailyLimitRule(settings));
        return first;
    }
}