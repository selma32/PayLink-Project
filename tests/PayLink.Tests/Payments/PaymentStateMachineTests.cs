using PayLink.Api.Payments;
using Xunit;
using static PayLink.Api.Payments.PaymentState;

namespace PayLink.Tests.Payments;

public class PaymentStateMachineTests
{
    private static readonly (PaymentState, PaymentState)[] AllowedPairs =
    {
        (Initiated, FundsHeld),    (Initiated, Rejected),
        (FundsHeld, SentToBiller),
         (SentToBiller, Completed), (SentToBiller, Failed), (SentToBiller, Unknown),
        (Unknown, Completed), (Unknown, Failed),
        (Failed, Refunded)
    };

    public static IEnumerable<object[]> Allowed =>
        AllowedPairs.Select(p => new object[] { p.Item1, p.Item2 });

    public static IEnumerable<object[]> Forbidden =>
        from f in Enum.GetValues<PaymentState>()
        from t in Enum.GetValues<PaymentState>()
        where !AllowedPairs.Contains((f, t))
        select new object[] { f, t };


    [Theory, MemberData(nameof(Allowed))]
    public void Allowed_transition_is_accepted(PaymentState from, PaymentState to)
        => Assert.True(PaymentStateMachine.CanTransition(from, to));


    [Theory, MemberData(nameof(Forbidden))]
    public void Forbidden_transition_is_refused(PaymentState from, PaymentState to)
        => Assert.False(PaymentStateMachine.CanTransition(from, to));

}