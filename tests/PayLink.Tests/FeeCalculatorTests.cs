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
}