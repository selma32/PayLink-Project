namespace PayLink.Api.Fees;

public class FeeSettings
{
    
    public string PromotionalBiller { get; set; } = string.Empty;

    public DateTime PromotionStartDate { get; set; }

    public DateTime PromotionEndDate { get; set; }
}
