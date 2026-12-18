using PayLink.Api.Fees;

namespace PayLink.Tests.Fees;

public class FeeCalculatorRulesTests
{
    private static FeeCalculator WithPromotion() => new(new FeeSettings
    {
        PromotionalBiller = "BillerA",
        PromotionStartDate = new DateTime(2026, 12, 1),
        PromotionEndDate = new DateTime(2026, 12, 31)
    });

    [Theory]
    [InlineData("2026-12-01")]   // first day is inside
    [InlineData("2026-12-31")]   // last day is inside
    public void Promotion_includes_its_first_and_last_day(string date)
        => Assert.Equal(0m, WithPromotion().CalculateFee("Electricity", 100m, "BillerA", DateTime.Parse(date)));

    [Theory]
    [InlineData("2026-11-30")]
    [InlineData("2027-01-01")]
    public void Promotion_does_not_apply_outside_its_dates(string date)
        => Assert.Equal(2.50m, WithPromotion().CalculateFee("Electricity", 100m, "BillerA", DateTime.Parse(date)));

    [Fact]
    public void Promotion_does_not_apply_to_another_biller()
        => Assert.Equal(2.50m, WithPromotion().CalculateFee("Electricity", 100m, "BillerB", new DateTime(2026, 12, 7)));

    [Fact]
    public void Unknown_service_type_has_no_fee()
        => Assert.Equal(0m, new FeeCalculator().CalculateFee("Gas", 100m));

    [Fact]
    public void Agent_commission_is_rounded_half_up_to_two_decimals()
        => Assert.Equal(0.45m, new FeeCalculator().CalculateAgentCommission(1.13m)); // 1.13 x 0.40 = 0.452
}