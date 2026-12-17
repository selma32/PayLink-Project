namespace PayLink.Api.Accounts;

public record WalletBalance(decimal Available, decimal Held);

public class WalletBalanceCalculator
{
    public WalletBalance Calculate(Guid walletId, IEnumerable<LedgerEntry> entries)
    {
        var list = entries.Where(e => e.WalletId == walletId).ToList();
        var available = list.Where(e => e.Bucket == BalanceBucket.Available).Sum(e => e.Amount);
        var held = list.Where(e => e.Bucket == BalanceBucket.Held).Sum(e => e.Amount);
        return new WalletBalance(available, held);
    }

}