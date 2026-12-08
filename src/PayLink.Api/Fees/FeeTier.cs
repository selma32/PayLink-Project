namespace PayLink.Api.Fees;

public class FeeTier
{
    public Guid Id { get; set; }
    public Guid FeeRuleId { get; set; }
    public decimal? UpToAmount { get; set; }       // 200.00; empty means "above the last tier"
    public decimal FeeAmount { get; set; }         // 2.00, then 4.00
}