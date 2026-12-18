using PayLink.Api.Accounts;
using PayLink.Api.Fees;
using PayLink.Api.Fraud;
using PayLink.Api.Integrations;

namespace PayLink.Api.Payments;

public interface IBillerPayer
{
    Task<BillerResult> PayAsync(
        string billerCode,
        string paymentReference,
        decimal amount,
        string billReference,
        CancellationToken cancellationToken = default);
}

// Bridges PaymentOrchestrator with the available biller adapters.
public class BillerPayer : IBillerPayer
{
    private readonly IEnumerable<IBillerAdapter> _adapters;

    public BillerPayer(IEnumerable<IBillerAdapter> adapters)
    {
        _adapters = adapters;
    }

    // Selects the correct adapter and forwards the payment request.
    public async Task<BillerResult> PayAsync(
        string billerCode,
        string paymentReference,
        decimal amount,
        string billReference,
        CancellationToken cancellationToken = default)
    {
        var adapter = _adapters.FirstOrDefault(a =>
            string.Equals(
                a.BillerCode,
                billerCode,
                StringComparison.OrdinalIgnoreCase));

        if (adapter is null)
            throw new NotSupportedException(
                $"No adapter registered for biller: {billerCode}");

        return await adapter.PayAsync(
            paymentReference,
            billReference,
            amount,
            cancellationToken);
    }
}
public class PaymentOrchestrator(
    PaymentService paymentService,
    IPaymentRepository repository,
    IServiceLookup services,
    FeeCalculator fees,
    IFraudContextProvider fraudContexts,
    FraudHandler fraudChain,
    IWalletService wallet,
    IBillerPayer billers,
    IPaymentNotifier notifier,
    TimeProvider clock)
{
    // Defines the maximum time to wait for the initial biller response.
    private static readonly TimeSpan BillerTimeout =
        TimeSpan.FromSeconds(10);

    public async Task<Payment> PayAsync(PaymentRequest request)
    {
        var service = await services.FindAsync(request.ServiceId);

        if (service is null || !service.IsActive)
            throw new ServiceUnavailableException();

        // Check idempotency.
        var repeated = repository.FindByKey(
            request.CustomerId,
            request.IdempotencyKey) is not null;

        var fee = fees.CalculateFee(
            service.FeeType,
            request.BillAmount,
            service.BillerCode,
            CairoNow());

        var payment = paymentService.CreatePayment(request, fee);

        if (repeated)
            return payment;

        // Fraud checks.
        var fraudContext = await fraudContexts.GetAsync(
            payment.CustomerId,
            payment.BillAmount);

        var fraud = fraudChain.Handle(fraudContext);

        if (!fraud.Passed)
            return Reject(payment, "FRAUD_REJECTED", fraud.Reason!);

        // Wallet hold.
        var walletId = await wallet.GetCustomerWalletIdAsync(
            payment.CustomerId);

        var hold = await wallet.HoldAsync(
            walletId,
            payment.Id,
            payment.TotalAmount);

        if (hold == HoldResult.InsufficientFunds)
        {
            return Reject(
                payment,
                "INSUFFICIENT_FUNDS",
                "Insufficient funds");
        }

        // Payment state transitions.
        Move(payment, PaymentState.FundsHeld, "FUNDS_HELD");

        Move(payment, PaymentState.SentToBiller, "SENT_TO_BILLER");

        // Call biller.
        var result = await CallBillerAsync(
            service,
            payment,
            request.BillReference);

        await ApplyResultAsync(
            service,
            payment,
            walletId,
            result);

        return payment;
    }

    // Calls the biller and handles timeout or communication errors.
    private async Task<BillerResult> CallBillerAsync(
        ServiceInfo service,
        Payment payment,
        string billReference)
    {
        using var timeoutCts = new CancellationTokenSource();

        try
        {
            var billerTask = billers.PayAsync(
                service.BillerCode,
                payment.Reference,
                payment.BillAmount,
                billReference,
                timeoutCts.Token);

            return await billerTask.WaitAsync(BillerTimeout);
        }
        catch (TimeoutException)
        {
            timeoutCts.Cancel();

            return new BillerResult(BillerOutcome.Timeout);
        }
        catch (OperationCanceledException)
        {
            return new BillerResult(BillerOutcome.Timeout);
        }
        catch (Exception)
        {
            return new BillerResult(BillerOutcome.Timeout);
        }
    }

    // Applies the initial biller response to the payment.
    private async Task ApplyResultAsync(
        ServiceInfo service,
        Payment payment,
        Guid walletId,
        BillerResult result)
    {
        switch (result.Outcome)
        {
            case BillerOutcome.Success:

                await wallet.ChargeAsync(
                    payment.Id,
                    walletId,
                    service.BillerId,
                    payment.BillAmount,
                    payment.FeeAmount);

                Move(
                    payment,
                    PaymentState.Completed,
                    "BILLER_CONFIRMED");

                notifier.PaymentCompleted(payment);
                break;

            case BillerOutcome.Timeout:

                // Mark the payment as Unknown when the biller does not respond.
                // The scheduler will determine when the next re-query should happen.
                Move(
                    payment,
                    PaymentState.Unknown,
                    "BILLER_TIMEOUT");

                notifier.PaymentProcessing(payment);
                break;

            case BillerOutcome.Refused:

                var reason = result.Reason ?? "Payment refused";

                payment.FailureReason = reason;

                // Record the payment failure.
                Move(
                    payment,
                    PaymentState.Failed,
                    "BILLER_REFUSED",
                    reason);

                // Release the held amount back to the customer's wallet.
                await wallet.ReleaseAsync(
                    payment.Id,
                    walletId,
                    payment.TotalAmount);

                // Record that the held funds were released.
                Move(
                    payment,
                    PaymentState.Refunded,
                    "HOLD_RELEASED");

                notifier.PaymentFailed(payment, reason);
                break;

            case BillerOutcome.Pending:

                notifier.PaymentProcessing(payment);
                break;
        }
    }

    // Handles the result of a re-query using the existing payment result logic.
    public async Task<bool> ApplyRequeryResultAsync(
        ServiceInfo service,
        Payment payment,
        BillerResult result)
    {
        // Only confirmed success or refusal are final outcomes.
        if (result.Outcome != BillerOutcome.Success &&
            result.Outcome != BillerOutcome.Refused)
        {
            return false;
        }

        var walletId = await wallet.GetCustomerWalletIdAsync(
            payment.CustomerId);

        // Reuse the existing success and refusal handling.
        await ApplyResultAsync(
            service,
            payment,
            walletId,
            result);

        // No more re-query is needed after a final outcome.
        payment.NextRequeryAt = null;

        repository.Update(payment);

        return true;
    }

    // Rejects a payment before sending it to the biller.
    // The promotion dates are Cairo calendar days. If the time zone is missing
    // (some minimal container images), fall back to UTC instead of failing the payment.
    private DateTime CairoNow()
    {
        var utc = clock.GetUtcNow();
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "Egypt Standard Time" : "Africa/Cairo");
            return TimeZoneInfo.ConvertTime(utc, zone).DateTime;
        }
        catch (TimeZoneNotFoundException)
        {
            return utc.UtcDateTime;
        }
    }
    private Payment Reject(
        Payment payment,
        string eventName,
        string reason)
    {
        payment.FailureReason = reason;

        Move(payment, PaymentState.Rejected, eventName, reason);
        notifier.PaymentFailed(payment, reason);

        return payment;
    }

    // Changes the payment state and persists the update.
    private void Move(
        Payment payment,
        PaymentState to,
        string eventName,
        string? detail = null)
    {
        payment.MoveTo(
            to,
            eventName,
            detail,
            clock.GetUtcNow());

        repository.Update(payment);
    }
}
