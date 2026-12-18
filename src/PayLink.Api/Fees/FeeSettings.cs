
namespace PayLink.Api.Fees;

public class FeeSettings
{
    public decimal ElectricityWaterFixedFee { get; set; } = 2.50m;

    public decimal MobileTopUpPercentage { get; set; } = 0.015m;

    public decimal MobileTopUpMinimumFee { get; set; } = 1m;

    public decimal InternetThreshold { get; set; } = 200m;

    public decimal InternetFeeAtOrBelowThreshold { get; set; } = 2m;

    public decimal InternetFeeAboveThreshold { get; set; } = 4m;

    public decimal AgentCommissionPercentage { get; set; } = 0.40m;

    public string PromotionalBiller { get; set; } = string.Empty;

    public DateTime PromotionStartDate { get; set; }

    public DateTime PromotionEndDate { get; set; }
    public FeeSettings Clone() => (FeeSettings)MemberwiseClone();
}
