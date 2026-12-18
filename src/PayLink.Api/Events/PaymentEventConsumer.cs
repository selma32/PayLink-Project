namespace PayLink.Api.Events;

// Reads events one by one and hands each to the processor. A failure is logged and retried
// a few times; it never reaches the payment.
public class PaymentEventConsumer(
    InProcessEventBus bus, IServiceScopeFactory scopes, ILogger<PaymentEventConsumer> logger) : BackgroundService
{
    private const int MaxAttempts = 5;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var paymentEvent in bus.Reader.ReadAllAsync(stoppingToken))
            await HandleWithRetryAsync(paymentEvent, stoppingToken);
    }

    private async Task HandleWithRetryAsync(PaymentEvent paymentEvent, CancellationToken stoppingToken)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<PaymentEventProcessor>().HandleAsync(paymentEvent);
                return;
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(e, "Handling {Kind} for payment {PaymentId} failed (attempt {Attempt}/{Max})",
                    paymentEvent.Kind, paymentEvent.PaymentId, attempt, MaxAttempts);
                await Task.Delay(TimeSpan.FromSeconds(attempt), stoppingToken);
            }
        }

        logger.LogError("Gave up on {Kind} for payment {PaymentId}", paymentEvent.Kind, paymentEvent.PaymentId);
    }
}