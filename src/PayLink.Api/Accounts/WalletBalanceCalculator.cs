namespace PayLink.Api.Accounts;

public record WalletBalance(decimal Available, decimal Held);

public class WalletBalanceCalculator
{
    public WalletBalance Calculate(Guid walletId, IEnumerable<LedgerEntry> entries)
    {
        var available = entries.Sum(e => e.Amount);
        return new WalletBalance(available, 0m);
    }

}