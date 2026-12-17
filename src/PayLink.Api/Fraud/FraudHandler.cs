namespace PayLink.Api.Fraud;

public abstract class FraudHandler
{
    private FraudHandler? _next;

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

        return _next?.Handle(context) ?? FraudResult.Pass();
    }

    protected abstract FraudResult Check(FraudContext context);
}