namespace PayLink.Api.Accounts;

public record WalletBalance(decimal Available, decimal Held);

public class WalletBalanceCalculator
{
    public WalletBalance Calculate(Guid walletId, IEnumerable<LedgerEntry> entries)
    => new WalletBalance(0m, 0m);

}