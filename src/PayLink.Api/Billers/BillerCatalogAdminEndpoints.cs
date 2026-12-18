namespace PayLink.Api.Billers;

public static class BillerCatalogEndpoints
{
    public static void MapBillerCatalogAdmin(this WebApplication app)
    {
        var g = app.MapGroup("/api/admin/billers").WithTags("Admin - Biller Catalog");
        // TODO: .RequireAuthorization(role ADMIN) once Person A's auth is merged

        g.MapPost("/", (CreateBillerRequest r, BillerCatalogService s, HttpContext c) =>
            Run(async () => Results.Created($"/api/admin/billers/{(await s.CreateBillerAsync(r, Actor(c))).Id}", null)));

        g.MapPut("/{id:guid}", (Guid id, UpdateBillerRequest r, BillerCatalogService s, HttpContext c) =>
            Run(async () => Results.Ok(await s.UpdateBillerAsync(id, r, Actor(c)))));

        g.MapPatch("/{id:guid}/active", (Guid id, SetActiveRequest r, BillerCatalogService s, HttpContext c) =>
            Run(async () => { await s.SetBillerActiveAsync(id, r, Actor(c)); return Results.NoContent(); }));

        g.MapPost("/{billerId:guid}/services", (Guid billerId, CreateServiceRequest r, BillerCatalogService s, HttpContext c) =>
            Run(async () => Results.Created($"/api/admin/billers/{billerId}/services", await s.AddServiceAsync(billerId, r, Actor(c)))));

        g.MapPut("/services/{id:guid}", (Guid id, UpdateServiceRequest r, BillerCatalogService s, HttpContext c) =>
            Run(async () => Results.Ok(await s.UpdateServiceAsync(id, r, Actor(c)))));

        g.MapPatch("/services/{id:guid}/active", (Guid id, SetActiveRequest r, BillerCatalogService s, HttpContext c) =>
            Run(async () => { await s.SetServiceActiveAsync(id, r, Actor(c)); return Results.NoContent(); }));
    }

    // Temporary: read actor from header until real auth exists.
    private static Guid? Actor(HttpContext c) =>
    Guid.TryParse(c.Request.Headers["X-Admin-Id"], out var id) && id != Guid.Empty
        ? id
        : null;

    private static async Task<IResult> Run(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (CatalogValidationException e) { return Results.BadRequest(new { error = e.Message }); }
        catch (CatalogNotFoundException e) { return Results.NotFound(new { error = e.Message }); }
        catch (CatalogConflictException e) { return Results.Conflict(new { error = e.Message }); }
    }
}