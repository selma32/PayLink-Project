namespace PayLink.Api.Payments;

// Defines the admin endpoint for retrieving daily payment totals.
public static class DailyPaymentReportEndpoints
{
    public static void MapDailyPaymentReportEndpoints(
        this WebApplication app)
    {
        // Groups admin payment report routes.
        var group = app.MapGroup("/api/admin/reports")
            .WithTags("Admin - Payment Reports");

        // Returns payment totals for the requested date.
        group.MapGet("/daily-totals", async (
            DateOnly date,
            DailyPaymentReportService reportService,
            CancellationToken ct) =>
        {
            // Generate the report for the requested date.
            var report = await reportService.GetDailyTotalsAsync(
                date,
                ct);

            return Results.Ok(new
            {
                Date = date,
                report.TotalPayments,
                report.SuccessfulPayments,
                report.FailedPayments,
                report.PendingPayments,
                report.TotalBillAmount,
                report.TotalFees,
                report.TotalAmount
            });
        })
        .WithName("GetDailyPaymentTotals")
        .WithSummary("Get daily payment totals for administrators.")
        .Produces(StatusCodes.Status200OK);
    }
}