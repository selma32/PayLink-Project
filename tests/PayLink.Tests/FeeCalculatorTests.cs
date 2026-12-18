using PayLink.Api.Fees;
namespace PayLink.Tests;

public class FeeCalculatorTests
{
    [Fact]
    public void CalculateFee_Electricity_Returns250()
    {
        // Arrange
        var calculator = new FeeCalculator();

        // Act
        var fee = calculator.CalculateFee("Electricity", 100m);

        // Assert
        Assert.Equal(2.50m, fee);

    }
    [Fact]
    public void CalculateFee_Water_Returns250()
    {
        // Arrange
        var calculator = new FeeCalculator();

        // Act
        var fee = calculator.CalculateFee("Water", 100m);

        // Assert
        Assert.Equal(2.50m, fee);
    }
    [Fact]
    public void CalculateFee_MobileTopUp_ReturnsPercentageFee()
    {
        // Arrange
        var calculator = new FeeCalculator();

        // Act
        var fee = calculator.CalculateFee("MobileTopUp", 100m);

        // Assert
        Assert.Equal(1.50m, fee);
    }
    [Fact]
    public void CalculateFee_MobileTopUp_AppliesMinimumFee()
    {
        // Arrange
        var calculator = new FeeCalculator();

        // Act
        var fee = calculator.CalculateFee("MobileTopUp", 50m);

        // Assert
        Assert.Equal(1m, fee);
    }
    [Fact]
    public void CalculateFee_Internet_Amount200_Returns2()
    {
        // Arrange
        var calculator = new FeeCalculator();

        // Act
        var fee = calculator.CalculateFee("Internet", 200m);

        // Assert
        Assert.Equal(2m, fee);
    }
    [Fact]
    public void CalculateFee_Internet_Amount201_Returns4()
    {
        var calculator = new FeeCalculator();

        var result = calculator.CalculateFee("Internet", 201m);

        Assert.Equal(4m, result);
    }
    [Fact]
    public void CalculateFee_PromotionalBillerDuringPromotion_ReturnsZero()
    {
        var settings = new FeeSettings
        {
            PromotionalBiller = "BillerA",
            PromotionStartDate = new DateTime(2026, 12, 1),
            PromotionEndDate = new DateTime(2026, 12, 31)
        };

        var calculator = new FeeCalculator(settings);

        decimal fee = calculator.CalculateFee(
            "Electricity",
            100m,
            "BillerA",
            new DateTime(2026, 12, 7)
        );

        Assert.Equal(0m, fee);
    }
    [Fact]
    public void CalculateAgentCommission_Returns40PercentOfServiceFee()
    {
        var calculator = new FeeCalculator();

        decimal commission = calculator.CalculateAgentCommission(2.50m);

        Assert.Equal(1.00m, commission);
    }

    [Fact]
    public void CalculateFee_UsesConfiguredFeeValues()
    {
        var settings = new FeeSettings
        {
            ElectricityWaterFixedFee = 3.25m,
            MobileTopUpPercentage = 0.02m,
            MobileTopUpMinimumFee = 1.50m,
            InternetThreshold = 300m,
            InternetFeeAtOrBelowThreshold = 2.75m,
            InternetFeeAboveThreshold = 5m,
            AgentCommissionPercentage = 0.50m
        };

        var calculator = new FeeCalculator(settings);

        Assert.Equal(3.25m, calculator.CalculateFee("Electricity", 100m));
        Assert.Equal(2m, calculator.CalculateFee("MobileTopUp", 100m));
        Assert.Equal(1.50m, calculator.CalculateFee("MobileTopUp", 50m));
        Assert.Equal(2.75m, calculator.CalculateFee("Internet", 300m));
        Assert.Equal(5m, calculator.CalculateFee("Internet", 301m));
        Assert.Equal(1.25m, calculator.CalculateAgentCommission(2.50m));
    }
    [Theory]
    [InlineData("2.344", "2.34")]
    [InlineData("2.345", "2.35")]
    [InlineData("2.346", "2.35")]
    [InlineData("1.999", "2.00")]
    public void CalculateFee_RoundsHalfUpToTwoDecimalPlaces(
        string amount,
        string expected)
    {
        var settings = new FeeSettings
        {
            MobileTopUpPercentage = 1m,
            MobileTopUpMinimumFee = 0m
        };

        var calculator = new FeeCalculator(settings);

        var fee = calculator.CalculateFee("MobileTopUp", decimal.Parse(amount));

        Assert.Equal(decimal.Parse(expected), fee);
    }
        [Fact]
    public void CalculateFee_PromotionalBillerCode_IgnoresCase()
    {
        var calculator = new FeeCalculator(new FeeSettings
        {
            PromotionalBiller = "ELECTROCO",
            PromotionStartDate = new DateTime(2026, 12, 1),
            PromotionEndDate = new DateTime(2026, 12, 31)
        });

        var fee = calculator.CalculateFee(
            "Electricity", 100m, "electroco", new DateTime(2026, 12, 7));

        Assert.Equal(0m, fee);
    }
}