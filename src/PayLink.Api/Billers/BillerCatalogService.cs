
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Api.Data;
using PayLink.Api.Payments;

namespace PayLink.Api.Billers;

public class BillerCatalogService(AppDbContext db, IOptions<BillerCatalogOptions> options) : IServiceLookup
{
    private readonly BillerCatalogOptions _options = options.Value;

    // ---------- Billers ----------
    public async Task<Biller> CreateBillerAsync(CreateBillerRequest r, Guid? actorId)
    {
        if (string.IsNullOrWhiteSpace(r.Reason))
            throw new CatalogValidationException("A reason is required for this change.");

        if (string.IsNullOrWhiteSpace(r.Code) || string.IsNullOrWhiteSpace(r.Name))
            throw new CatalogValidationException("Biller code and name are required.");

        if (r.TimeoutSeconds <= 0)
            throw new CatalogValidationException("Timeout must be greater than 0.");

        var category = ParseEnum<BillerCategory>(r.Category, "category");
        var integration = ParseEnum<IntegrationType>(r.IntegrationType, "integration type");

        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.Billers.AnyAsync(b => b.Code == code))
            throw new CatalogConflictException($"Biller code {code} already exists.");

        var biller = new Biller
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = r.Name.Trim(),
            Category = category,
            IntegrationType = integration,
            BaseUrl = r.BaseUrl,
            TimeoutSeconds = r.TimeoutSeconds,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        db.Billers.Add(biller);
        Audit(actorId, "CREATE_BILLER", "Biller", biller.Id, null, Snapshot(biller), r.Reason);

        await db.SaveChangesAsync();
        return biller;
    }

    public async Task<Biller> UpdateBillerAsync(Guid id, UpdateBillerRequest r, Guid? actorId)
    {
        if (string.IsNullOrWhiteSpace(r.Reason))
            throw new CatalogValidationException("A reason is required for this change.");

        var biller = await db.Billers.FindAsync(id)
            ?? throw new CatalogNotFoundException("Biller not found.");

        if (r.TimeoutSeconds <= 0)
            throw new CatalogValidationException("Timeout must be greater than 0.");

        var old = Snapshot(biller);
        biller.Name = r.Name.Trim();
        biller.BaseUrl = r.BaseUrl;
        biller.TimeoutSeconds = r.TimeoutSeconds;

        Audit(actorId, "UPDATE_BILLER", "Biller", biller.Id, old, Snapshot(biller), r.Reason);
        await db.SaveChangesAsync();
        return biller;
    }

    public async Task SetBillerActiveAsync(Guid id, SetActiveRequest r, Guid? actorId)
    {
        if (string.IsNullOrWhiteSpace(r.Reason))
            throw new CatalogValidationException("A reason is required for this change.");

        var biller = await db.Billers.FindAsync(id)
            ?? throw new CatalogNotFoundException("Biller not found.");

        var old = Snapshot(biller);
        biller.IsActive = r.IsActive;

        Audit(actorId, r.IsActive ? "ENABLE_BILLER" : "DISABLE_BILLER",
            "Biller", id, old, Snapshot(biller), r.Reason);

        await db.SaveChangesAsync();
    }

    // ---------- Services ----------
    public async Task<BillerService> AddServiceAsync(Guid billerId, CreateServiceRequest r, Guid? actorId)
    {
        if (string.IsNullOrWhiteSpace(r.Reason))
            throw new CatalogValidationException("A reason is required for this change.");

        if (!await db.Billers.AnyAsync(b => b.Id == billerId))
            throw new CatalogNotFoundException("Biller not found.");

        ValidateService(r.Name, r.MinAmount, r.MaxAmount, r.Fields);

        var service = new BillerService
        {
            Id = Guid.NewGuid(),
            BillerId = billerId,
            Name = r.Name.Trim(),
            MinAmount = r.MinAmount,
            MaxAmount = r.MaxAmount,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        db.BillerServices.Add(service);
        db.ServiceInputFields.AddRange(ToFields(service.Id, r.Fields));

        Audit(actorId, "ADD_SERVICE", "BillerService", service.Id,
            null, Snapshot(service, r.Fields), r.Reason);

        await db.SaveChangesAsync();
        return service;
    }

    public async Task<BillerService> UpdateServiceAsync(Guid id, UpdateServiceRequest r, Guid? actorId)
    {
        if (string.IsNullOrWhiteSpace(r.Reason))
            throw new CatalogValidationException("A reason is required for this change.");

        var service = await db.BillerServices.FindAsync(id)
            ?? throw new CatalogNotFoundException("Service not found.");

        ValidateService(r.Name, r.MinAmount, r.MaxAmount, r.Fields);

        var oldFields = await db.ServiceInputFields
            .Where(f => f.ServiceId == id)
            .ToListAsync();

        var old = Snapshot(service, oldFields.Select(f =>
            new InputFieldDto(f.Name, f.FieldType.ToString(), f.IsRequired, f.DisplayOrder)).ToList());

        service.Name = r.Name.Trim();
        service.MinAmount = r.MinAmount;
        service.MaxAmount = r.MaxAmount;

        db.ServiceInputFields.RemoveRange(oldFields);
        db.ServiceInputFields.AddRange(ToFields(id, r.Fields));

        Audit(actorId, "EDIT_SERVICE", "BillerService", id,
            old, Snapshot(service, r.Fields), r.Reason);

        await db.SaveChangesAsync();
        return service;
    }

    public async Task SetServiceActiveAsync(Guid id, SetActiveRequest r, Guid? actorId)
    {
        if (string.IsNullOrWhiteSpace(r.Reason))
            throw new CatalogValidationException("A reason is required for this change.");

        var service = await db.BillerServices.FindAsync(id)
            ?? throw new CatalogNotFoundException("Service not found.");

        var old = Snapshot(service, null);
        service.IsActive = r.IsActive;

        Audit(actorId, r.IsActive ? "ENABLE_SERVICE" : "DISABLE_SERVICE",
            "BillerService", id, old, Snapshot(service, null), r.Reason);

        await db.SaveChangesAsync();
    }

    // ---------- Helpers ----------
    private void ValidateService(string name, decimal min, decimal max, List<InputFieldDto> fields)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new CatalogValidationException("Service name is required.");

        if (min < _options.MinPayment || max > _options.MaxPayment)
            throw new CatalogValidationException(
                $"Service range must be inside {_options.MinPayment}–{_options.MaxPayment} EGP.");

        if (min > max)
            throw new CatalogValidationException("Minimum amount cannot be above maximum amount.");

        if (fields is null || fields.Count == 0)
            throw new CatalogValidationException("At least one input field is required.");

        if (fields.Select(f => f.Name).Distinct().Count() != fields.Count)
            throw new CatalogValidationException("Input field names must be unique.");

        foreach (var f in fields)
            ParseEnum<InputFieldType>(f.FieldType, "input field type");
    }

    // Find service and link it to biller for PaymentOrchestrator
    public async Task<ServiceInfo?> FindAsync(
        Guid serviceId,
        CancellationToken ct = default)
    {
        var result = await (
            from service in db.BillerServices
            join biller in db.Billers
                on service.BillerId equals biller.Id
            where service.Id == serviceId
            select new
            {
                ServiceId = service.Id,
                BillerId = biller.Id,
                BillerCode = biller.Code,
                Category = biller.Category,
                IsActive = service.IsActive && biller.IsActive
            }
        ).FirstOrDefaultAsync(ct);

        if (result is null)
            return null;

        return new ServiceInfo(
            result.ServiceId,
            result.BillerId,
            result.BillerCode,
            result.Category switch
            {
                BillerCategory.Mobile => "MobileTopUp",
                _ => result.Category.ToString()
            },
            result.IsActive
        );
    }

    private static T ParseEnum<T>(string value, string label) where T : struct, Enum =>
        Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new CatalogValidationException(
                $"Invalid {label}. Allowed: {string.Join(", ", Enum.GetNames<T>())}.");

    private static IEnumerable<ServiceInputField> ToFields(Guid serviceId, List<InputFieldDto> fields) =>
        fields.Select(f => new ServiceInputField
        {
            Id = Guid.NewGuid(),
            ServiceId = serviceId,
            Name = f.Name,
            FieldType = ParseEnum<InputFieldType>(f.FieldType, "input field type"),
            IsRequired = f.IsRequired,
            DisplayOrder = f.DisplayOrder
        });

    private static string Snapshot(Biller b) => JsonSerializer.Serialize(new
    {
        b.Code,
        b.Name,
        Category = b.Category.ToString(),
        IntegrationType = b.IntegrationType.ToString(),
        b.BaseUrl,
        b.TimeoutSeconds,
        b.IsActive
    });

    private static string Snapshot(BillerService s, List<InputFieldDto>? fields) => JsonSerializer.Serialize(new
    {
        s.Name,
        s.MinAmount,
        s.MaxAmount,
        s.IsActive,
        Fields = fields
    });

    private void Audit(Guid? actorId, string action, string entityType, Guid entityId,
        string? oldValue, string? newValue, string reason) =>
        db.AuditLogs.Add(new AuditLog
        {
            ActorId = actorId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId.ToString(),
            OldValue = oldValue,
            NewValue = newValue,
            Reason = reason,
            CreatedAt = DateTime.UtcNow
        });
}
