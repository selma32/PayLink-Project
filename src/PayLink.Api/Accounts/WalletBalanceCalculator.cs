namespace PayLink.Api.Accounts;

public record WalletBalance(decimal Available, decimal Held);

public class WalletBalanceCalculator
{
    public WalletBalance Calculate(Guid walletId, IEnumerable<LedgerEntry> entries)
    {
        var own = entries.Where(e => e.WalletId == walletId).ToList();
        return new WalletBalance(
            SumOf(own, BalanceBucket.Available),
            SumOf(own, BalanceBucket.Held));
    }

    private static decimal SumOf(IEnumerable<LedgerEntry> entries, BalanceBucket bucket)
        => entries.Where(e => e.Bucket == bucket).Sum(e => e.Amount);
}