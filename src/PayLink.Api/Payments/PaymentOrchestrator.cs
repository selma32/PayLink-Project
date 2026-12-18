using PayLink.Api.Accounts;
using PayLink.Api.Fees;
using PayLink.Api.Fraud;
using PayLink.Api.Integrations;

namespace PayLink.Api.Payments;

// Defines how the system sends a payment request to the biller.
public interface IBillerPayer
{
    Task<BillerResult> PayAsync(
        string billerCode,
        string paymentReference,
        decimal amount,
        string billReference,
        CancellationToken cancellationToken = default);
}

// Coordinates the steps needed to pay a bill.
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
    // Sets the first re-query time after a biller timeout.
    private static readonly TimeSpan FirstRequeryDelay =
        TimeSpan.FromMinutes(1);

    // Maximum time allowed for the biller to respond.
    private static readonly TimeSpan BillerTimeout =
        TimeSpan.FromSeconds(10);

    // Main method that coordinates the payment process.
    public async Task<Payment> PayAsync(PaymentRequest request)
    {
        // Find the requested service and check that it is active.
        var service = await services.FindAsync(request.ServiceId);

        if (service is null || !service.IsActive)
            throw new ServiceUnavailableException();

        // Check whether this request was already processed.
        var repeated = repository.FindByKey(
            request.CustomerId,
            request.IdempotencyKey) is not null;

        // Calculate the service fee.
        var fee = fees.CalculateFee(
            service.FeeType,
            request.BillAmount);

        // Create the payment or return the existing one.
        var payment = paymentService.CreatePayment(request, fee);

        if (repeated)
            return payment;

        // Get the customer's information for fraud checks.
        var fraudContext = await fraudContexts.GetAsync(
            payment.CustomerId,
            payment.BillAmount);

        // Run the fraud rules.
        var fraud = fraudChain.Handle(fraudContext);

        if (!fraud.Passed)
            return Reject(payment, "FRAUD_REJECTED", fraud.Reason!);

        // Get the customer's wallet.
        var walletId = await wallet.GetCustomerWalletIdAsync(
            payment.CustomerId);

        // Reserve the bill amount and fee before contacting the biller.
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

        // Update the payment state after successfully holding the funds.
        Move(payment, PaymentState.FundsHeld, "FUNDS_HELD");

        // Mark the payment as sent to the biller.
        Move(payment, PaymentState.SentToBiller, "SENT_TO_BILLER");

        // Send the payment request to the biller.
        var result = await CallBillerAsync(
            service,
            payment,
            request.BillReference);

        // Handle the biller's response.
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

            // Wait for the biller response for at most 10 seconds.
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

    // Handles successful, timed-out, or pending biller responses.
    private async Task ApplyResultAsync(
        ServiceInfo service,
        Payment payment,
        Guid walletId,
        BillerResult result)
    {
        switch (result.Outcome)
        {
            // The biller confirmed the payment.
            case BillerOutcome.Success:

                // Charge the reserved amount and split bill amount and fee.
                await wallet.ChargeAsync(
                    payment.Id,
                    walletId,
                    service.BillerId,
                    payment.BillAmount,
                    payment.FeeAmount);

                // Mark the payment as completed after charging.
                Move(
                    payment,
                    PaymentState.Completed,
                    "BILLER_CONFIRMED");

                // Notify the customer that the payment is complete.
                notifier.PaymentCompleted(payment);
                break;

            // The biller did not respond within the allowed time.
            case BillerOutcome.Timeout:

                // Schedule the first re-query after one minute.
                payment.NextRequeryAt =
                    clock.GetUtcNow().UtcDateTime + FirstRequeryDelay;

                // Keep the funds on hold because the result is unknown.
                Move(
                    payment,
                    PaymentState.Unknown,
                    "BILLER_TIMEOUT");

                // Inform the customer that the payment is still processing.
                notifier.PaymentProcessing(payment);
                break;

            // The biller accepted the request but has not finished processing.
            case BillerOutcome.Pending:

                // Keep the current state and inform the customer.
                notifier.PaymentProcessing(payment);
                break;

            // Full biller refusal handling will be added in Task 5.
            case BillerOutcome.Refused:
                throw new NotImplementedException(
                    "Biller refusal handling will be implemented in Task 5.");
        }
    }

    // Rejects a payment before it is sent to the biller.
    // Used for fraud rejection and insufficient funds.
    private Payment Reject(
        Payment payment,
        string eventName,
        string reason)
    {
        payment.FailureReason = reason;

        Move(
            payment,
            PaymentState.Rejected,
            eventName,
            reason);

        notifier.PaymentFailed(payment, reason);

        return payment;
    }

    // Records a payment state change and saves the updated payment.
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