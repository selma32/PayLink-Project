using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Accounts;
using PayLink.Api.Data;
using PayLink.Api.Payments;

namespace PayLink.Api.Integrations;

public record TopUpNetCallback(string Reference, string? TopupId, string Status)
{
    [JsonIgnore]
    public bool IsSuccess => string.Equals(Status, "SUCCESS", StringComparison.OrdinalIgnoreCase);

    [JsonIgnore]
    public bool IsFailed => string.Equals(Status, "FAILED", StringComparison.OrdinalIgnoreCase);
}

public enum CallbackResult { Processed, Duplicate, Conflict, Early, NotFound }

// Hard case 6: TopUpNet may call back twice. The money operations are idempotent and the state
// change is a conditional update (WHERE status = the state we read), so only one callback wins.
public class TopUpNetCallbackHandler(AppDbContext db, IWalletService wallet)
{
    private const string BillerCode = "TOPUPNET";

    public async Task<CallbackResult> HandleAsync(TopUpNetCallback callback, CancellationToken ct = default)
    {
        if (!callback.IsSuccess && !callback.IsFailed)
            throw new ArgumentException($"Unknown callback status: {callback.Status}", nameof(callback));

        var clock = Stopwatch.StartNew();
        var billerId = await db.Billers.AsNoTracking()
            .Where(b => b.Code == BillerCode).Select(b => b.Id).SingleAsync(ct);
        var payment = await db.Payments.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Reference == callback.Reference, ct);

        var result = payment is null
            ? CallbackResult.NotFound
            : await ProcessAsync(payment, callback, billerId, ct);

        await LogAsync(billerId, payment?.Id, callback, result, clock.ElapsedMilliseconds, ct);
        return result;
    }

    private async Task<CallbackResult> ProcessAsync(Payment payment, TopUpNetCallback callback,
        Guid billerId, CancellationToken ct)
    {
        if (payment.Status is PaymentState.Initiated or PaymentState.FundsHeld)
            return CallbackResult.Early;                      // we have not sent it yet

        if (payment.Status is not (PaymentState.SentToBiller or PaymentState.Unknown))
            return SameResult(payment.Status, callback)
                ? CallbackResult.Duplicate                    // same answer again
                : CallbackResult.Conflict;                    // the opposite answer, or a Rejected payment

        var walletId = await wallet.GetCustomerWalletIdAsync(payment.CustomerId);
        return callback.IsSuccess
            ? await CompleteAsync(payment, walletId, billerId, ct)
            : await FailAsync(payment, walletId, ct);
    }

    private async Task<CallbackResult> CompleteAsync(Payment payment, Guid walletId, Guid billerId,
        CancellationToken ct)
    {
        await wallet.ChargeAsync(payment.Id, walletId, billerId, payment.BillAmount, payment.FeeAmount);

        var moved = await MoveAsync(payment.Id, payment.Status, PaymentState.Completed,
            "CALLBACK_SUCCESS", null, null, ct);
        return moved ? CallbackResult.Processed : CallbackResult.Duplicate;
    }

    private async Task<CallbackResult> FailAsync(Payment payment, Guid walletId, CancellationToken ct)
    {
        const string reason = "TopUpNet reported the top-up as failed";

        await wallet.ReleaseAsync(payment.Id, walletId, payment.TotalAmount);

        if (!await MoveAsync(payment.Id, payment.Status, PaymentState.Failed,
                "CALLBACK_FAILED", reason, reason, ct))
            return CallbackResult.Duplicate;

        await MoveAsync(payment.Id, PaymentState.Failed, PaymentState.Refunded,
            "HOLD_RELEASED", null, null, ct);
        return CallbackResult.Processed;
    }

    // Changes the status only if it is still 'from'. Returns false if someone else got there first.
    private async Task<bool> MoveAsync(Guid paymentId, PaymentState from, PaymentState to,
        string eventName, string? detail, string? failureReason, CancellationToken ct)
    {
        if (!PaymentStateMachine.CanTransition(from, to))
            throw new InvalidOperationException($"Transition {from} -> {to} is not allowed.");

        var rows = await db.Payments
            .Where(p => p.Id == paymentId && p.Status == from)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Status, to)
                .SetProperty(p => p.UpdatedAt, DateTime.UtcNow)
                .SetProperty(p => p.NextRequeryAt, (DateTime?)null)
                .SetProperty(p => p.FailureReason, p => failureReason ?? p.FailureReason), ct);
        if (rows != 1) return false;

        db.PaymentStatusHistories.Add(new PaymentStatusHistory
        {
            PaymentId = paymentId,
            FromStatus = from,
            ToStatus = to,
            Event = eventName,
            Detail = detail
        });
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static bool SameResult(PaymentState status, TopUpNetCallback callback) =>
        callback.IsSuccess
            ? status == PaymentState.Completed
            : status is PaymentState.Failed or PaymentState.Refunded;

    private async Task LogAsync(Guid billerId, Guid? paymentId, TopUpNetCallback callback,
        CallbackResult result, long milliseconds, CancellationToken ct)
    {
        db.BillerInteractions.Add(new BillerInteraction
        {
            BillerId = billerId,
            PaymentId = paymentId,
            PaymentReference = callback.Reference,
            InteractionType = InteractionType.Callback,
            Outcome = ToOutcome(result, callback),
            RequestPayload = JsonSerializer.Serialize(callback),
            ResponsePayload = result.ToString(),
            DurationMs = (int)milliseconds
        });
        await db.SaveChangesAsync(ct);
    }

    private static InteractionOutcome ToOutcome(CallbackResult result, TopUpNetCallback callback) => result switch
    {
        CallbackResult.Processed => callback.IsSuccess ? InteractionOutcome.Success : InteractionOutcome.Refused,
        CallbackResult.Duplicate => InteractionOutcome.Duplicate,
        CallbackResult.Conflict => InteractionOutcome.Conflict,
        CallbackResult.Early => InteractionOutcome.Early,
        _ => InteractionOutcome.NotFound
    };
}
