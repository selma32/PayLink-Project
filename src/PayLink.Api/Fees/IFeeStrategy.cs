namespace PayLink.Api.Fees;

public interface IFeeStrategy
{
    decimal Calculate(decimal amount);
}