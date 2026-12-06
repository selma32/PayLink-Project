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
}