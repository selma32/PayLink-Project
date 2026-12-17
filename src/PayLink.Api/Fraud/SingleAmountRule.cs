using System.Globalization;

namespace PayLink.Api.Fraud;

public class SingleAmountRule(FraudSettings settings) : FraudHandler
{
    protected override FraudResult Check(FraudContext context)
    {
        if (context.BillAmount < settings.MinPayment)
            return FraudResult.Reject($"Amount below the {Money(settings.MinPayment)} minimum");

        if (context.BillAmount > settings.MaxPayment)
            return FraudResult.Reject($"Amount above the {Money(settings.MaxPayment)} maximum");

        return FraudResult.Pass();
    }

    private static string Money(decimal value) => value.ToString("N2", CultureInfo.InvariantCulture);
}