using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Billers;

public class BillerCatalogQueryService(AppDbContext db)
{
    public async Task<List<CatalogBillerDto>> GetActiveCatalogAsync()
    {
        var billers = await db.Billers.AsNoTracking()
            .Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();

        var billerIds = billers.Select(b => b.Id).ToList();

        var services = await db.BillerServices.AsNoTracking()
            .Where(s => s.IsActive && billerIds.Contains(s.BillerId))
            .OrderBy(s => s.Name).ToListAsync();

        var serviceIds = services.Select(s => s.Id).ToList();

        var fields = await db.ServiceInputFields.AsNoTracking()
            .Where(f => serviceIds.Contains(f.ServiceId))
            .OrderBy(f => f.DisplayOrder).ToListAsync();

        var fieldsByService = fields.ToLookup(f => f.ServiceId);
        var servicesByBiller = services.ToLookup(s => s.BillerId);

        return billers
            .Select(b => new CatalogBillerDto(b.Id, b.Code, b.Name, b.Category.ToString(),
                servicesByBiller[b.Id].Select(s => ToDto(s, fieldsByService[s.Id])).ToList()))
            .Where(b => b.Services.Count > 0)
            .ToList();
    }

    public async Task<CatalogServiceDto> GetServiceAsync(Guid serviceId)
    {
        var service = await db.BillerServices.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == serviceId && s.IsActive);

        var billerActive = service is not null &&
            await db.Billers.AnyAsync(b => b.Id == service.BillerId && b.IsActive);
            
        if (service is null || !billerActive)
            throw new CatalogNotFoundException("Service not found.");

        var fields = await db.ServiceInputFields.AsNoTracking()
            .Where(f => f.ServiceId == serviceId).OrderBy(f => f.DisplayOrder).ToListAsync();
        return ToDto(service, fields);
    }

    private static CatalogServiceDto ToDto(BillerService s, IEnumerable<ServiceInputField> fields) =>
        new(s.Id, s.Name, s.MinAmount, s.MaxAmount,
            fields.Select(f => new CatalogFieldDto(f.Name, f.FieldType.ToString(), f.IsRequired)).ToList());
}