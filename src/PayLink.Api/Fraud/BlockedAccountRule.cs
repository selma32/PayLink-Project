namespace PayLink.Api.Fraud;

public class BlockedAccountRule : FraudHandler
{
    protected override FraudResult Check(FraudContext context)
        => context.IsBlocked ? FraudResult.Reject("Account blocked") : FraudResult.Pass();
}