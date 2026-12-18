using PayLink.Api.Fees;

namespace PayLink.Tests.Fees;

public class FeeStrategyTests
{
    [Theory]
    [InlineData(10)]
    [InlineData(5000)]
    public void Fixed_fee_ignores_the_amount(decimal amount)
        => Assert.Equal(2.50m, new FixedFeeStrategy(2.50m).Calculate(amount));

    [Fact]
    public void Percentage_fee_takes_a_percent_of_the_amount()
        => Assert.Equal(3.00m, new PercentageFeeStrategy(0.015m, 1m).Calculate(200m));

    [Fact]
    public void Percentage_fee_never_goes_below_the_minimum()
        => Assert.Equal(1m, new PercentageFeeStrategy(0.015m, 1m).Calculate(50m));

    [Theory]
    [InlineData(1, 2)]
    [InlineData(200, 2)]
    [InlineData(200.01, 4)]
    [InlineData(5000, 4)]
    public void Tiered_fee_changes_just_above_the_threshold(decimal amount, decimal expected)
        => Assert.Equal(expected, new TieredFeeStrategy(200m, 2m, 4m).Calculate(amount));
}