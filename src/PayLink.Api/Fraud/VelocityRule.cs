using PayLink.Api.Accounts;
namespace PayLink.Api.Fraud;

public class VelocityRule(FraudSettings settings, IAccountBlocker blocker) : FraudHandler
{
    protected override FraudResult Check(FraudContext context)
    {
        if (context.RecentPaymentCount <= settings.VelocityMaxPayments)
            return FraudResult.Pass();

        blocker.Block(
            context.CustomerId,
            TimeSpan.FromMinutes(settings.BlockMinutes),
            $"Velocity rule: more than {settings.VelocityMaxPayments} payments in 60 seconds");

        return FraudResult.Reject($"Too many payments, account blocked for {settings.BlockMinutes} minutes");
    }
}