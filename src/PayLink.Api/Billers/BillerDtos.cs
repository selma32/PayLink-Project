using System.ComponentModel.DataAnnotations;

namespace PayLink.Api.Billers;

public record BillerCatalogOptions
{
    public decimal MinPayment { get; set; } = 5m;
    public decimal MaxPayment { get; set; } = 10000m;
}

public record CreateBillerRequest(
    string Code,
    string Name,
    string Category,
    string IntegrationType,
    string? BaseUrl,
    int TimeoutSeconds,
    string Reason
);


public record UpdateBillerRequest(
    string Name,
    string? BaseUrl,
    int TimeoutSeconds,
    string Reason
);

public record InputFieldDto(
    string Name,
    string FieldType,
    bool IsRequired,
    int DisplayOrder
);

public record CreateServiceRequest(
    string Name,
    decimal MinAmount,
    decimal MaxAmount,
    List<InputFieldDto> Fields,
    string Reason
);

public record UpdateServiceRequest(
    string Name,
    decimal MinAmount,
    decimal MaxAmount,
    List<InputFieldDto> Fields,
    string Reason
);

public record SetActiveRequest(bool IsActive, string Reason);

public class CatalogValidationException(string message) : Exception(message);
public class CatalogNotFoundException(string message) : Exception(message);
public class CatalogConflictException(string message) : Exception(message);
