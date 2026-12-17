using PayLink.Api.Accounts;

namespace PayLink.Tests;

public class WalletBalanceCalculatorTests
{
    private static readonly Guid WalletId = Guid.NewGuid();

    [Fact]
    public void A_wallet_with_no_entries_has_a_zero_balance()
    {
        var calculator = new WalletBalanceCalculator();

        var balance = calculator.Calculate(WalletId, new List<LedgerEntry>());

        Assert.Equal(0m, balance.Available);
        Assert.Equal(0m, balance.Held);
    }
}