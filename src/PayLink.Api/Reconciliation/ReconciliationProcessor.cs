using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Reconciliation;

public class ReconciliationProcessor
{
    private readonly AppDbContext _db;
    private readonly ReconciliationService _reconciliationService;

    public ReconciliationProcessor(
        AppDbContext db,
        ReconciliationService reconciliationService)
    {
        _db = db;
        _reconciliationService = reconciliationService;
    }

    public async Task ProcessAsync(Guid settlementFileId)
    {
        var settlementFile = await _db.SettlementFiles
            .FirstOrDefaultAsync(x => x.Id == settlementFileId);

        if (settlementFile == null)
        {
            throw new InvalidOperationException(
                "Settlement file was not found.");
        }

        settlementFile.MatchedCount = 0;
        settlementFile.DifferenceCount = 0;
        settlementFile.ReconciledAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
    }
}
