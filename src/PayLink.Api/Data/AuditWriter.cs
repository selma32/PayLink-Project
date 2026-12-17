namespace PayLink.Api.Data;

public class AuditWriter
{
    private readonly AppDbContext _db;

    public AuditWriter(AppDbContext db) => _db = db;

    public AuditLog Add(Guid? actorId, string action, string entityType, string entityId,
      string reason, string? oldValue = null, string? newValue = null, string? paymentReference = null)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("An audit record needs a reason (who, when and why).", nameof(reason));

        var log = new AuditLog
        {
            ActorId = actorId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Reason = reason,
            OldValue = oldValue,
            NewValue = newValue,
            PaymentReference = paymentReference
        };
        _db.AuditLogs.Add(log);   // added, not saved: the caller saves it with the money change
        return log;
    }
}