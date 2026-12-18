namespace PayLink.Api.Accounts;

public interface IAccountBlocker
{
    void Block(Guid customerId, TimeSpan duration, string reason);
}