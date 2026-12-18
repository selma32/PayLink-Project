namespace PayLink.Api.Fees;

public class TieredFeeStrategy(decimal threshold, decimal feeAtOrBelow, decimal feeAbove) : IFeeStrategy
{
    public decimal Calculate(decimal amount) => amount <= threshold ? feeAtOrBelow : feeAbove;
}