namespace PayLink.Api.Fraud;


/// One link in the fraud check chain. Each rule decides pass or reject.
/// The chain stops at the first rejection and returns its reason.

public abstract class FraudHandler
{
    private FraudHandler? _next;

    ///Links the next rule and returns it, so links can be chained.
    public FraudHandler SetNext(FraudHandler next)
    {
        _next = next;
        return next;
    }

    public FraudResult Handle(FraudContext context)
    {
        var result = Check(context);

        if (!result.Passed)
            return result;

        return _next is null ? FraudResult.Pass() : _next.Handle(context);
    }

    ///The rule itself: pass, or reject with a reason.
    protected abstract FraudResult Check(FraudContext context);
}