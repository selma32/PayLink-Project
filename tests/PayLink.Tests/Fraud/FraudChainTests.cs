using PayLink.Api.Fraud;
using Xunit;

namespace PayLink.Tests.Fraud;

public class FraudChainTests
{
    private sealed class StubRule(FraudResult result) : FraudHandler
    {
        public int Calls { get; private set; }

        protected override FraudResult Check(FraudContext context)
        {
            Calls++;
            return result;
        }
    }

    private static readonly FraudContext Context = new(Guid.NewGuid(), 350.00m);

    [Fact]
    public void Passes_when_every_rule_passes()
    {
        var first = new StubRule(FraudResult.Pass());
        var second = new StubRule(FraudResult.Pass());
        first.SetNext(second);

        var result = first.Handle(Context);

        Assert.True(result.Passed);
        Assert.Equal(1, second.Calls);
    }

    [Fact]
    public void Stops_at_the_first_rejection_and_returns_its_reason()
    {
        var first = new StubRule(FraudResult.Reject("Account blocked"));
        var second = new StubRule(FraudResult.Pass());
        first.SetNext(second);

        var result = first.Handle(Context);

        Assert.False(result.Passed);
        Assert.Equal("Account blocked", result.Reason);
        Assert.Equal(0, second.Calls);
    }
}