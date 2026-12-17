using PayLink.Api.Accounts;

namespace PayLink.Tests;

public class WalletBalanceCalculatorTests
{
    private static readonly Guid WalletId = Guid.NewGuid();
    private static LedgerEntry Entry(Guid walletId, LedgerEntryType type, BalanceBucket bucket, decimal amount)
    => new()
    {
        WalletId = walletId,
        EntryType = type,
        Bucket = bucket,
        Amount = amount,
        TransactionId = Guid.NewGuid()
    };

    [Fact]
    public void A_wallet_with_no_entries_has_a_zero_balance()
    {
        var calculator = new WalletBalanceCalculator();

        var balance = calculator.Calculate(WalletId, new List<LedgerEntry>());

        Assert.Equal(0m, balance.Available);
        Assert.Equal(0m, balance.Held);
    }
    [Fact]
    public void A_top_up_of_500_gives_an_available_balance_of_500()
    {
        var calculator = new WalletBalanceCalculator();
        var entries = new List<LedgerEntry>
        {
            Entry(WalletId, LedgerEntryType.TopUp, BalanceBucket.Available, 500m)
        };

        var balance = calculator.Calculate(WalletId, entries);

        Assert.Equal(500m, balance.Available);
        Assert.Equal(0m, balance.Held);
    }
    [Fact]
    public void A_hold_moves_money_from_available_to_held()
    {
        var calculator = new WalletBalanceCalculator();
        var entries = new List<LedgerEntry>
        {
            Entry(WalletId, LedgerEntryType.TopUp, BalanceBucket.Available, 500m),
            Entry(WalletId, LedgerEntryType.Hold, BalanceBucket.Available, -352.50m),
            Entry(WalletId, LedgerEntryType.Hold, BalanceBucket.Held, 352.50m)
        };

        var balance = calculator.Calculate(WalletId, entries);

        Assert.Equal(147.50m, balance.Available);
        Assert.Equal(352.50m, balance.Held);
    }
    [Fact]
    public void Entries_of_another_wallet_are_ignored()
    {
        var calculator = new WalletBalanceCalculator();
        var otherWalletId = Guid.NewGuid();
        var entries = new List<LedgerEntry>
        {
            Entry(WalletId, LedgerEntryType.TopUp, BalanceBucket.Available, 100m),
            Entry(otherWalletId, LedgerEntryType.TopUp, BalanceBucket.Available, 999m)
        };

        var balance = calculator.Calculate(WalletId, entries);

        Assert.Equal(100m, balance.Available);
        Assert.Equal(0m, balance.Held);
    }
}