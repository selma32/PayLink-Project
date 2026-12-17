namespace PayLink.Api.Billers;

public record CatalogFieldDto(
    string Name,
    string FieldType,
    bool IsRequired
);

public record CatalogServiceDto(
    Guid Id,
    string Name,
    decimal MinAmount,
    decimal MaxAmount,
    List<CatalogFieldDto> Fields
);
public record CatalogBillerDto(
    Guid Id,
    string Code,
    string Name,
    string Category,
    List<CatalogServiceDto> Services
);