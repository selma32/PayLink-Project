using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PayLink.Api.Integrations;

namespace PayLink.Api.Payments;

// Runs scheduled re-query attempts for payments with Unknown status.
public class PaymentRequeryScheduler : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PaymentRequeryScheduler> _logger;

    // Checks for due payments every 15 seconds.
    private static readonly TimeSpan PollingInterval =
        TimeSpan.FromSeconds(15);

    public PaymentRequeryScheduler(
        IServiceScopeFactory scopeFactory,
        ILogger<PaymentRequeryScheduler> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // Keeps checking for payments until the application stops.
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessDuePaymentsAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                // Stops gracefully when the application is shutting down.
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error while processing due payments.");
            }

            await Task.Delay(PollingInterval, stoppingToken);
        }
    }

    // Retrieves and processes payments whose re-query time has arrived.
    private async Task ProcessDuePaymentsAsync(
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<IPaymentRepository>();

        var payments = await repository.GetPaymentsDueForRequeryAsync(
            DateTime.UtcNow,
            cancellationToken);

        foreach (var payment in payments)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            try
            {
                await ProcessPaymentAsync(
                    payment,
                    scope.ServiceProvider,
                    cancellationToken);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                // Does not count application shutdown as a failed attempt.
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Re-query failed for payment {PaymentId}.",
                    payment.Id);

                // Retry only if the payment still has no final answer.
                if (payment.Status is PaymentState.Unknown or PaymentState.SentToBiller)
                    ScheduleNextAttempt(payment);

                repository.Update(payment);
            }
        }
    }

    // Re-queries one payment and delegates result handling to the orchestrator.
    private async Task ProcessPaymentAsync(
        Payment payment,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var repository = services.GetRequiredService<IPaymentRepository>();
        var serviceLookup = services.GetRequiredService<IServiceLookup>();
        var adapters = services.GetRequiredService<IEnumerable<IBillerAdapter>>();
        var orchestrator = services.GetRequiredService<PaymentOrchestrator>();

        // Schedules the first re-query if no schedule exists yet.
        if (payment.NextRequeryAt == null && payment.RequeryCount == 0)
        {
            var firstDelay = RequeryPolicy.DelayBefore(0);

            if (firstDelay.HasValue)
            {
                payment.NextRequeryAt = DateTime.UtcNow + firstDelay.Value;
                repository.Update(payment);
            }

            return;
        }

        var service = await serviceLookup.FindAsync(
            payment.ServiceId,
            cancellationToken);

        if (service is null)
        {
            ScheduleNextAttempt(payment);
            repository.Update(payment);
            return;
        }

        // Selects the adapter responsible for this biller's service.
        var adapter = adapters.FirstOrDefault(
            a => a.BillerCode == service.BillerCode);

        if (adapter is null)
        {
            ScheduleNextAttempt(payment);
            repository.Update(payment);
            return;
        }

        var paymentReference =
            payment.BillerPaymentRef ?? payment.Reference;

        var result = await adapter.RequeryAsync(
            paymentReference,
            cancellationToken);

        // Saves the biller's reference for future re-query attempts.
        if (result.BillerPaymentRef is not null)
            payment.BillerPaymentRef = result.BillerPaymentRef;

        // Delegates payment outcome handling to the orchestrator.
        var isFinal = await orchestrator.ApplyRequeryResultAsync(
            service,
            payment,
            result);

        // Schedule another attempt only when the result is not final.
        if (!isFinal)
            ScheduleNextAttempt(payment);

        repository.Update(payment);
    }

    // Schedules the next retry using the shared re-query policy.
    private static void ScheduleNextAttempt(Payment payment)
    {
        payment.RequeryCount++;

        var delay = RequeryPolicy.DelayBefore(payment.RequeryCount);

        if (delay.HasValue)
        {
            payment.NextRequeryAt = DateTime.UtcNow + delay.Value;
        }
        else
        {
            // Stop automatic retries after the third attempt.
            payment.NextRequeryAt = null;
        }
    }
}