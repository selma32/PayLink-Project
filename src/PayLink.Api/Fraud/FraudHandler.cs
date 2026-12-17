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
        => throw new NotImplementedException();

    protected abstract FraudResult Check(FraudContext context);
}