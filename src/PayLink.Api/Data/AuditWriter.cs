namespace PayLink.Api.Data;

public class AuditWriter
{
    private readonly AppDbContext _db;

    public AuditWriter(AppDbContext db) => _db = db;

    public AuditLog Add(Guid? actorId, string action, string entityType, string entityId,
        string reason, string? oldValue = null, string? newValue = null, string? paymentReference = null)
        => throw new NotImplementedException();
}