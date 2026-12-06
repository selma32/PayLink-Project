namespace PayLink.Api.Fees;

public class FeeCalculator
{
    public decimal CalculateFee(string serviceType, decimal amount)
    {
        if (serviceType == "Electricity" || serviceType == "Water")
        {
            return 2.50m;
        }

        if (serviceType == "MobileTopUp")
        {
            decimal fee = amount * 0.015m;
            return Math.Max(fee, 1m);
        }

        if (serviceType == "Internet")
        {
            if (amount <= 200m)
            {
                return 2m;
            }

            return 4m;
        }

        return 0m;
    }
}