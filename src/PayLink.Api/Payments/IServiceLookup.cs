namespace PayLink.Api.Payments;

public record ServiceInfo(
    Guid ServiceId,
    Guid BillerId,
    string BillerCode,
    string FeeType,
    bool IsActive);

public interface IServiceLookup
{
    Task<ServiceInfo?> FindAsync(
        Guid serviceId,
        CancellationToken ct = default);
}