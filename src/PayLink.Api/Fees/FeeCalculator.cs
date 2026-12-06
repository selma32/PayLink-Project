namespace PayLink.Api.Fees;

public class FeeCalculator
{
    public decimal CalculateFee(string serviceType, decimal amount)
    {
        if (serviceType == "Electricity" || serviceType == "Water")
        {
            return 2.50m;
        }

        return 0m;
    }
}