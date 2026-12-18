using PayLink.Api.Data;

namespace PayLink.Api.Reconciliation;

public class SettlementFileService(AppDbContext db, SettlementFileParser parser)
{
    public Task<SettlementFile> UploadAsync(
        string billerCode, DateOnly settlementDate, string fileName, string json)
        => throw new NotImplementedException();
}