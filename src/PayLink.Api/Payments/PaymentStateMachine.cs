using static PayLink.Api.Payments.PaymentState;

namespace PayLink.Api.Payments;

public static class PaymentStateMachine
{
    // Allowed transitions from section 2.5 of the brief.
    // Completed, Rejected and Refunded are final: they have no row here.
    private static readonly HashSet<(PaymentState From, PaymentState To)> Allowed = new()
    {
        (Initiated, FundsHeld),
        (Initiated, Rejected),

        (FundsHeld, SentToBiller),

        (SentToBiller, Completed),
        (SentToBiller, Failed),
        (SentToBiller, Unknown),

        // Unknown is never refunded directly: it must become Failed first.
        (Unknown, Completed),
        (Unknown, Failed),

        (Failed, Refunded)
    };

    public static bool CanTransition(PaymentState from, PaymentState to)
        => Allowed.Contains((from, to));
}