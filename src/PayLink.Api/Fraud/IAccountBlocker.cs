namespace PayLink.Api.Fraud;

public interface IAccountBlocker
{
    void Block(Guid customerId, TimeSpan duration, string reason);
}