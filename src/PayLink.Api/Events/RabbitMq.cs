using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Api.Data;
using PayLink.Api.Reconciliation;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace PayLink.Api.Events;

public class RabbitMqOptions
{
    public string Host { get; set; } = "localhost";
    public string User { get; set; } = "paylink";
    public string Password { get; set; } = "paylink_dev";
    public string PaymentQueue { get; set; } = "paylink.payment-events";
    public string ReconciliationQueue { get; set; } = "paylink.reconciliation";
}

public record ReconciliationRequested(Guid SettlementFileId);

public interface IReconciliationPublisher
{
    void Publish(ReconciliationRequested message);
}

// Used when no broker is configured (tests, local runs): the admin calls /run by hand.
public class NoOpReconciliationPublisher : IReconciliationPublisher
{
    public void Publish(ReconciliationRequested message) { }
}

public sealed class RabbitMqConnection(IOptions<RabbitMqOptions> options) : IAsyncDisposable
{
    private IConnection? _connection;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<IConnection> GetAsync(CancellationToken ct = default)
    {
        if (_connection is { IsOpen: true }) return _connection;
        await _gate.WaitAsync(ct);
        try
        {
            if (_connection is { IsOpen: true }) return _connection;
            var o = options.Value;
            var factory = new ConnectionFactory { HostName = o.Host, UserName = o.User, Password = o.Password };
            _connection = await factory.CreateConnectionAsync(ct);
            return _connection;
        }
        finally { _gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
    }
}

public class RabbitMqPublisher(
    RabbitMqConnection connection, IOptions<RabbitMqOptions> options, ILogger<RabbitMqPublisher> logger)
    : IEventPublisher, IReconciliationPublisher
{
    public void Publish(PaymentEvent paymentEvent) => _ = SendAsync(options.Value.PaymentQueue, paymentEvent);
    public void Publish(ReconciliationRequested message) => _ = SendAsync(options.Value.ReconciliationQueue, message);

    // Fire and forget on purpose: a broker problem must never fail a payment.
    private async Task SendAsync<T>(string queue, T message)
    {
        try
        {
            var conn = await connection.GetAsync();
            await using var channel = await conn.CreateChannelAsync();
            await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false);
            var body = JsonSerializer.SerializeToUtf8Bytes(message);
            await channel.BasicPublishAsync("", queue, false, new BasicProperties { Persistent = true }, body);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Could not publish {Type} to {Queue}", typeof(T).Name, queue);
        }
    }
}

public class RabbitMqConsumer(
    RabbitMqConnection connection, IOptions<RabbitMqOptions> options,
    IServiceScopeFactory scopes, ILogger<RabbitMqConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            IConnection conn;
            while (true)   // the broker may still be starting
            {
                try { conn = await connection.GetAsync(ct); break; }
                catch (Exception e) when (!ct.IsCancellationRequested)
                {
                    logger.LogWarning("RabbitMQ is not ready yet: {Message}", e.Message);
                    await Task.Delay(TimeSpan.FromSeconds(3), ct);
                }
            }

            var channel = await conn.CreateChannelAsync(cancellationToken: ct);
            await channel.BasicQosAsync(0, 10, false, ct);

            await ListenAsync<PaymentEvent>(channel, options.Value.PaymentQueue,
                (sp, e) => sp.GetRequiredService<PaymentEventProcessor>().HandleAsync(e), ct);

            await ListenAsync<ReconciliationRequested>(channel, options.Value.ReconciliationQueue, async (sp, m) =>
            {
                var db = sp.GetRequiredService<AppDbContext>();
                var file = await db.SettlementFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == m.SettlementFileId);
                if (file is null || file.ReconciledAt is not null) return;   // idempotent
                await sp.GetRequiredService<ReconciliationProcessor>().ProcessAsync(m.SettlementFileId);
            }, ct);

            await Task.Delay(Timeout.Infinite, ct);
        }
        catch (OperationCanceledException) { }
    }

    private async Task ListenAsync<T>(IChannel channel, string queue, Func<IServiceProvider, T, Task> handle, CancellationToken ct)
    {
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var message = JsonSerializer.Deserialize<T>(ea.Body.Span)!;
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await handle(scope.ServiceProvider, message);
                    await channel.BasicAckAsync(ea.DeliveryTag, false);
                    return;
                }
                catch (Exception e)
                {
                    logger.LogWarning(e, "Handling {Queue} failed (attempt {Attempt}/3)", queue, attempt);
                    await Task.Delay(TimeSpan.FromSeconds(attempt));
                }
            }
            logger.LogError("Gave up on a message from {Queue}", queue);
            await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: false);
        };
        await channel.BasicConsumeAsync(queue, autoAck: false, consumer, ct);
    }
}