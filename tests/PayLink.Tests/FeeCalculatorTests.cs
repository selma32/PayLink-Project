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
}