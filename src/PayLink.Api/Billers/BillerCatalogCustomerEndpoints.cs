namespace PayLink.Api.Billers;

public static class BillerCatalogCustomerEndpoints
{
    public static void MapBillerCatalogCustomer(this WebApplication app)
    {
        var g = app.MapGroup("/api/billers").WithTags("Biller Catalog");
        // TODO: .RequireAuthorization() once Person A's auth is merged (Q9: logged-in customers only)

        g.MapGet("/", async (BillerCatalogQueryService q) =>
            Results.Ok(await q.GetActiveCatalogAsync()));

        g.MapGet("/services/{id:guid}", async (Guid id, BillerCatalogQueryService q) =>
        {
            try { return Results.Ok(await q.GetServiceAsync(id)); }
            catch (CatalogNotFoundException e) { return Results.NotFound(new { error = e.Message }); }
        });
    }
}