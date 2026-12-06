namespace PayLink.Api.Fees;

public class FeeCalculator
{
    private readonly FeeSettings _settings;
    public FeeCalculator()
        : this(new FeeSettings())
    {
    }
    public FeeCalculator(FeeSettings settings)
    {
        _settings = settings;
    }

    public decimal CalculateFee(string serviceType, decimal amount)
    {
        return CalculateFee(serviceType, amount, null, DateTime.Now);
    }

    public decimal CalculateFee(
        string serviceType,
        decimal amount,
        string? biller,
        DateTime transactionDate)
    {
        if (biller == _settings.PromotionalBiller &&
            transactionDate.Date >= _settings.PromotionStartDate.Date &&
            transactionDate.Date <= _settings.PromotionEndDate.Date)
        {
            return 0m;
        }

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
            return amount <= 200m ? 2m : 4m;
        }

        return 0m;
    }
    public decimal CalculateAgentCommission(decimal serviceFee)
    {
        return serviceFee * 0.40m;
    }
}