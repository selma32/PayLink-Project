namespace PayLink.Payments;

public static class PaymentStateMachine
{
    private static readonly HashSet<(PaymentState, PaymentState)> Allowed = new()
    {
        (PaymentState.Initiated, PaymentState.FundsHeld),
        (PaymentState.Initiated, PaymentState.Rejected),
        (PaymentState.FundsHeld, PaymentState.SentToBiller),
        (PaymentState.SentToBiller, PaymentState.Completed),
        (PaymentState.SentToBiller, PaymentState.Failed),
        (PaymentState.SentToBiller, PaymentState.Unknown),
        (PaymentState.Unknown, PaymentState.Completed),
        (PaymentState.Unknown, PaymentState.Failed),
        (PaymentState.Failed, PaymentState.Refunded)
    };

    public static bool CanTransition(PaymentState from, PaymentState to)
        => Allowed.Contains((from, to));
}