using System.Globalization;
using PayLink.Api.Fraud;
using Xunit;
using PayLink.Api.Accounts;

namespace PayLink.Tests.Fraud;

public class FraudRulesTests
{
    private sealed class FakeAccountBlocker : IAccountBlocker
    {
        public int Calls { get; private set; }
        public TimeSpan LastDuration { get; private set; }

        public void Block(Guid customerId, TimeSpan duration, string reason)
        {
            Calls++;
            LastDuration = duration;
        }
    }

    private static decimal D(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    private static FraudContext Ctx(string amount = "350.00", bool blocked = false,
        bool verified = false, string today = "0", int recent = 1)
        => new(Guid.NewGuid(), D(amount), blocked, verified, D(today), recent);

    private readonly FraudSettings _settings = new();

    // ---- Blocked account ----
    [Fact]
    public void Blocked_account_is_rejected()
    {
        var result = new BlockedAccountRule().Handle(Ctx(blocked: true));

        Assert.False(result.Passed);
        Assert.Equal("Account blocked", result.Reason);
    }

    [Fact]
    public void Active_account_passes()
        => Assert.True(new BlockedAccountRule().Handle(Ctx()).Passed);

    // ---- Single payment range ----
    [Theory]
    [InlineData("5.00", true)]
    [InlineData("4.99", false)]
    [InlineData("10000.00", true)]
    [InlineData("10000.01", false)]
    public void Amount_range_boundaries(string amount, bool shouldPass)
        => Assert.Equal(shouldPass, new SingleAmountRule(_settings).Handle(Ctx(amount)).Passed);

    [Fact]
    public void Amount_reasons_are_exact()
    {
        var rule = new SingleAmountRule(_settings);

        Assert.Equal("Amount below the 5.00 minimum", rule.Handle(Ctx("4.99")).Reason);
        Assert.Equal("Amount above the 10,000.00 maximum", rule.Handle(Ctx("10000.01")).Reason);
    }

    // ---- Daily limit ----
    [Theory]
    [InlineData("4800.00", "200.00", false, true)]    // exactly 5,000 is allowed
    [InlineData("4800.00", "200.01", false, false)]   // basic account over the limit
    [InlineData("4800.00", "200.01", true, true)]     // verified account still under 30,000
    [InlineData("29900.00", "100.01", true, false)]   // verified account over the limit
    public void Daily_limit(string today, string amount, bool verified, bool shouldPass)
    {
        var result = new DailyLimitRule(_settings).Handle(Ctx(amount, verified: verified, today: today));

        Assert.Equal(shouldPass, result.Passed);
        if (!shouldPass)
            Assert.Equal("Daily limit exceeded", result.Reason);
    }

    // ---- Velocity ----
    [Fact]
    public void Five_payments_in_the_window_pass()
    {
        var blocker = new FakeAccountBlocker();

        var result = new VelocityRule(_settings, blocker).Handle(Ctx(recent: 5));

        Assert.True(result.Passed);
        Assert.Equal(0, blocker.Calls);
    }

    [Fact]
    public void Sixth_payment_is_rejected_and_blocks_the_account_for_ten_minutes()
    {
        var blocker = new FakeAccountBlocker();

        var result = new VelocityRule(_settings, blocker).Handle(Ctx(recent: 6));

        Assert.False(result.Passed);
        Assert.Equal(1, blocker.Calls);
        Assert.Equal(TimeSpan.FromMinutes(10), blocker.LastDuration);
    }

    // ---- The whole chain ----
    [Fact]
    public void Valid_payment_passes_the_whole_chain()
        => Assert.True(FraudChainBuilder.Build(_settings, new FakeAccountBlocker()).Handle(Ctx()).Passed);

    [Fact]
    public void Blocked_account_is_rejected_before_velocity_is_checked()
    {
        var blocker = new FakeAccountBlocker();
        var chain = FraudChainBuilder.Build(_settings, blocker);

        var result = chain.Handle(Ctx(blocked: true, recent: 6));

        Assert.Equal("Account blocked", result.Reason);
        Assert.Equal(0, blocker.Calls);
    }
}