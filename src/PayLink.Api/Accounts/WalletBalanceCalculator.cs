namespace PayLink.Api.Accounts;

public record WalletBalance(decimal Available, decimal Held);

public class WalletBalanceCalculator
{
    public WalletBalance Calculate(Guid walletId, IEnumerable<LedgerEntry> entries)
        => throw new NotImplementedException();
}