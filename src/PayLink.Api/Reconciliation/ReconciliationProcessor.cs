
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
        // 1. Find the settlement file.
        var settlementFile = await _db.SettlementFiles
            .FirstOrDefaultAsync(x => x.Id == settlementFileId);

        if (settlementFile == null)
        {
            throw new InvalidOperationException(
                "Settlement file was not found.");
        }
        if (settlementFile.ReconciledAt != null)
        {
            return;
        }

        // 2. Get the Cairo timezone and calculate the settlement day in UTC.
        var cairoTimeZone = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows()
                ? "Egypt Standard Time"
                : "Africa/Cairo");

        var localStart = settlementFile.SettlementDate
            .ToDateTime(TimeOnly.MinValue);

        var localEnd = settlementFile.SettlementDate
            .AddDays(1)
            .ToDateTime(TimeOnly.MinValue);

        var startUtc = TimeZoneInfo.ConvertTimeToUtc(
            localStart, cairoTimeZone);

        var endUtc = TimeZoneInfo.ConvertTimeToUtc(
            localEnd, cairoTimeZone);

        // 3. Load entries belonging to this settlement file.
        var entries = await _db.SettlementEntries
            .Where(x => x.SettlementFileId == settlementFileId)
            .ToListAsync();

        // 4. Load payments belonging to this biller and settlement day.
        var payments = await (
            from payment in _db.Payments
            join service in _db.BillerServices
                on payment.ServiceId equals service.Id
            where service.BillerId == settlementFile.BillerId
                && payment.CreatedAt >= startUtc
                && payment.CreatedAt < endUtc
            select payment
        ).ToListAsync();

        // 5. Compare PayLink payments with biller settlement entries.
        var differences = _reconciliationService.Compare(
            settlementFileId,
            payments,
            entries);

        // 6. Persist detected differences.
        _db.ReconciliationDifferences.AddRange(differences);

        // 7. Calculate matched entries.
        var matchedPayments = payments
        .Where(payment =>
            payment.Status == PayLink.Api.Payments.PaymentState.Completed)
        .Select(payment => (payment.Reference, payment.BillAmount))
        .ToHashSet();

        settlementFile.MatchedCount = entries.Count(entry =>
            matchedPayments.Contains(
                (entry.PaymentReference, entry.Amount)));

        settlementFile.DifferenceCount = differences.Count;
        settlementFile.ReconciledAt = DateTime.UtcNow;

        // 8. Save everything to the database.
        await _db.SaveChangesAsync();
    }
}
