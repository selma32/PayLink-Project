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
    private static readonly TimeSpan FirstRequeryDelay =
        TimeSpan.FromMinutes(1);
    private static readonly TimeSpan BillerTimeout =
    TimeSpan.FromSeconds(10);

    public async Task<Payment> PayAsync(PaymentRequest request)
    {
        var service = await services.FindAsync(request.ServiceId);

        if (service is null || !service.IsActive)
            throw new ServiceUnavailableException();

        // Check idempotency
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

        // Fraud checks
        var fraudContext = await fraudContexts.GetAsync(
            payment.CustomerId,
            payment.BillAmount);

        var fraud = fraudChain.Handle(fraudContext);

        if (!fraud.Passed)
            return Reject(payment, "FRAUD_REJECTED", fraud.Reason!);

        // Wallet hold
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

        // Payment state transitions
        Move(payment, PaymentState.FundsHeld, "FUNDS_HELD");

        Move(payment, PaymentState.SentToBiller, "SENT_TO_BILLER");

        // Call biller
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

                payment.NextRequeryAt =
                    clock.GetUtcNow().UtcDateTime + FirstRequeryDelay;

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