namespace PayLink.Api.Fees;

public class FixedFeeStrategy(decimal fee) : IFeeStrategy
{
    public decimal Calculate(decimal amount) => throw new NotImplementedException();
}