namespace PayLink.Api.Fees;

public enum FeeType { Fixed, Percentage, Tiered }

public class FeeRule
{
    public Guid Id { get; set; }
    public Guid BillerId { get; set; }             // one rule set per biller
    public FeeType FeeType { get; set; }
    public decimal? FixedAmount { get; set; }      // 2.50 for electricity and water
    public decimal? Percentage { get; set; }       // 0.015 for mobile top-up
    public decimal? MinFee { get; set; }           // 1.00 for mobile top-up
    public decimal CommissionRate { get; set; } = 0.40m;
    public DateOnly? PromoStartDate { get; set; }  // fee is 0 inside the promotion period
    public DateOnly? PromoEndDate { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}