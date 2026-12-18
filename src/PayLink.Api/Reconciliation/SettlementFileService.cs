using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PayLink.Api.Data;

namespace PayLink.Api.Reconciliation;

// Saves a biller's settlement file and its entries so the reconciliation can run on them.
public class SettlementFileService(AppDbContext db, SettlementFileParser parser)
{
    private const int MaxReferenceLength = 50;     // the payment_reference column size
    private const int MaxFileNameLength = 200;

    public async Task<SettlementFile> UploadAsync(
        string billerCode, DateOnly settlementDate, string fileName, string json)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new ArgumentException("A biller code is required.", nameof(billerCode));

        var code = billerCode.Trim().ToUpperInvariant();
        var biller = await db.Billers.AsNoTracking().FirstOrDefaultAsync(b => b.Code.ToUpper() == code)
            ?? throw new KeyNotFoundException($"Biller '{code}' does not exist.");

        var entries = Parse(json);
        Validate(entries);

        if (await db.SettlementFiles.AnyAsync(f => f.BillerId == biller.Id && f.SettlementDate == settlementDate))
            throw AlreadyUploaded(code, settlementDate);

        var file = new SettlementFile
        {
            Id = Guid.NewGuid(),
            BillerId = biller.Id,
            SettlementDate = settlementDate,
            FileName = Truncate(fileName)
        };

        foreach (var entry in entries)
        {
            entry.Id = Guid.NewGuid();
            entry.SettlementFileId = file.Id;
            entry.PaidAt = AsUtc(entry.PaidAt);
        }

        db.SettlementFiles.Add(file);
        db.SettlementEntries.AddRange(entries);

        try
        {
            await db.SaveChangesAsync();      // the file and all its entries are saved together
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // two uploads at the same moment: the other one won
            db.ChangeTracker.Clear();
            throw AlreadyUploaded(code, settlementDate);
        }

        return file;
    }

    private IReadOnlyList<SettlementEntry> Parse(string json)
    {
        try
        {
            return parser.Parse(json);
        }
        catch (JsonException e)
        {
            throw new ArgumentException($"The settlement file is not valid: {e.Message}");
        }
    }

    private static void Validate(IReadOnlyList<SettlementEntry> entries)
    {
        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.PaymentReference)
                || entry.PaymentReference.Length > MaxReferenceLength)
                throw new ArgumentException(
                    $"Every entry needs a paymentReference of at most {MaxReferenceLength} characters.");

            if (entry.Amount <= 0 || decimal.Round(entry.Amount, 2) != entry.Amount)
                throw new ArgumentException(
                    $"Entry {entry.PaymentReference} has an invalid amount: it must be positive with at most 2 decimals.");
        }

        var duplicate = entries.GroupBy(e => e.PaymentReference).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new ArgumentException($"The reference {duplicate.Key} appears more than once in the file.");
    }

    // timestamptz needs UTC. A time written without a zone is taken as UTC.
    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static string Truncate(string fileName)
        => fileName.Length <= MaxFileNameLength ? fileName : fileName[..MaxFileNameLength];

    private static InvalidOperationException AlreadyUploaded(string code, DateOnly day)
        => new($"A settlement file for {code} on {day:yyyy-MM-dd} was already uploaded.");
}