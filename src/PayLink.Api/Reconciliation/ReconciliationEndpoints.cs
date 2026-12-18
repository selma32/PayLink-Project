using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Events;
namespace PayLink.Api.Reconciliation;

public static class ReconciliationEndpoints
{
    public static void MapReconciliationAdmin(this WebApplication app)
    {
        var g = app.MapGroup("/api/admin/reconciliation").WithTags("Admin - Reconciliation");
        // TODO: .RequireAuthorization(role ADMIN) once Person A's auth is merged

        // The body is the biller's settlement JSON: { "entries": [ { paymentReference, amount, paidAt } ] }
        g.MapPost("/files", async (
            string billerCode, DateOnly date, string? fileName,
            HttpRequest request, SettlementFileService files, IReconciliationPublisher publisher) =>
        {
            using var reader = new StreamReader(request.Body);
            var json = await reader.ReadToEndAsync();

            try
            {
                var file = await files.UploadAsync(
                    billerCode, date, fileName ?? $"{billerCode}-{date:yyyy-MM-dd}.json", json);
                publisher.Publish(new ReconciliationRequested(file.Id));
                return Results.Created($"/api/admin/reconciliation/files/{file.Id}", Summary(file));
            }
            catch (KeyNotFoundException e) { return Results.NotFound(new { error = e.Message }); }
            catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
            catch (InvalidOperationException e) { return Results.Conflict(new { error = e.Message }); }
        });

        g.MapPost("/files/{id:guid}/run", async (Guid id, AppDbContext db, ReconciliationProcessor processor) =>
        {
            var file = await db.SettlementFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id);
            if (file is null) return Results.NotFound(new { error = "Settlement file not found." });
            if (file.ReconciledAt is not null)
                return Results.Conflict(new { error = "This file was already reconciled." });

            await processor.ProcessAsync(id);

            var done = await db.SettlementFiles.AsNoTracking().FirstAsync(f => f.Id == id);
            return Results.Ok(Summary(done));
        });

        g.MapGet("/files/{id:guid}", async (Guid id, AppDbContext db) =>
        {
            var file = await db.SettlementFiles.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id);
            if (file is null) return Results.NotFound(new { error = "Settlement file not found." });

            var rows = await db.ReconciliationDifferences.AsNoTracking()
                .Where(d => d.SettlementFileId == id)
                .ToListAsync();

            var differences = rows.Select(d => new
            {
                d.Id,
                Type = d.DifferenceType.ToString(),
                d.PaymentId,
                d.SettlementEntryId,
                Status = d.ReviewStatus.ToString()
            });

            return Results.Ok(new { file = Summary(file), differences });
        });
    }

    private static object Summary(SettlementFile f) => new
    {
        f.Id,
        f.BillerId,
        f.SettlementDate,
        f.FileName,
        f.ReconciledAt,
        f.MatchedCount,
        f.DifferenceCount
    };
}