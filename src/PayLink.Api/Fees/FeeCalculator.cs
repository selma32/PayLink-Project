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
            return RoundFee(_settings.ElectricityWaterFixedFee);
        }

        if (serviceType == "MobileTopUp")
        {
            decimal fee = amount * _settings.MobileTopUpPercentage;

            return RoundFee(
                Math.Max(fee, _settings.MobileTopUpMinimumFee));
        }

        if (serviceType == "Internet")
        {
            return RoundFee(
                amount <= _settings.InternetThreshold
                    ? _settings.InternetFeeAtOrBelowThreshold
                    : _settings.InternetFeeAboveThreshold);
        }

        return 0m;
    }

    public decimal CalculateAgentCommission(decimal serviceFee)
    {
        return RoundFee(serviceFee * _settings.AgentCommissionPercentage);
    }

    private static decimal RoundFee(decimal fee)
    {
        return Math.Round(fee, 2, MidpointRounding.AwayFromZero);
    }
}