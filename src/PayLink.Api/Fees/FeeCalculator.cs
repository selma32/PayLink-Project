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
    public decimal AgentCommissionRate => _settings.AgentCommissionPercentage;

    public decimal CalculateFee(string serviceType, decimal amount)
        => CalculateFee(serviceType, amount, null, DateTime.UtcNow);

    public decimal CalculateFee(
        string serviceType,
        decimal amount,
        string? biller,
        DateTime transactionDate)
    {
        if (IsInPromotion(biller, transactionDate))
            return 0m;

        var strategy = ChooseStrategy(serviceType);

        return strategy is null ? 0m : RoundFee(strategy.Calculate(amount));
    }

    public decimal CalculateAgentCommission(decimal serviceFee)
        => RoundFee(serviceFee * _settings.AgentCommissionPercentage);

    private IFeeStrategy? ChooseStrategy(string serviceType) => serviceType switch
    {
        "Electricity" or "Water" => new FixedFeeStrategy(_settings.ElectricityWaterFixedFee),
        "MobileTopUp" => new PercentageFeeStrategy(
            _settings.MobileTopUpPercentage,
            _settings.MobileTopUpMinimumFee),
        "Internet" => new TieredFeeStrategy(
            _settings.InternetThreshold,
            _settings.InternetFeeAtOrBelowThreshold,
            _settings.InternetFeeAboveThreshold),
        _ => null
    };

    private bool IsInPromotion(string? biller, DateTime transactionDate)
    => !string.IsNullOrEmpty(biller)
    && string.Equals(biller, _settings.PromotionalBiller, StringComparison.OrdinalIgnoreCase)
    && transactionDate.Date >= _settings.PromotionStartDate.Date
    && transactionDate.Date <= _settings.PromotionEndDate.Date;

    private static decimal RoundFee(decimal fee)
        => Math.Round(fee, 2, MidpointRounding.AwayFromZero);
}