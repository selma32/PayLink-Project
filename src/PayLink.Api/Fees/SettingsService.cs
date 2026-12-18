using Microsoft.Extensions.Options;
using PayLink.Api.Data;
using PayLink.Api.Fraud;

namespace PayLink.Api.Fees;

public class SettingsService(AppDbContext db, AuditWriter audit, IOptions<FeeSettings> feeDefaults)
{
    public Task<Dictionary<string, string>> GetAllAsync() => throw new NotImplementedException();

    public Task UpdateAsync(string key, string value, Guid actorId, string reason)
        => throw new NotImplementedException();

    public FeeSettings LoadFeeSettings() => throw new NotImplementedException();

    public FraudSettings LoadFraudSettings() => throw new NotImplementedException();
}