namespace PayLink.Api.Fees;

public class PercentageFeeStrategy(decimal percentage, decimal minimumFee) : IFeeStrategy
{
    public decimal Calculate(decimal amount) => throw new NotImplementedException();
}