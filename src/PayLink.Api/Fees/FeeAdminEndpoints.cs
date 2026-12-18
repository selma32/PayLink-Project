namespace PayLink.Api.Fees;

public record UpdateSettingRequest(string Value, string Reason);

public static class FeeAdminEndpoints
{
    public static void MapFeeAdmin(this WebApplication app)
    {
        var g = app.MapGroup("/api/admin/settings").WithTags("Admin - Fees and Limits");
        // TODO: .RequireAuthorization(role ADMIN) once Person A's auth is merged

        g.MapGet("/", async (SettingsService s) => Results.Ok(await s.GetAllAsync()));

        g.MapPut("/{key}", async (string key, UpdateSettingRequest r, SettingsService s, HttpContext c) =>
        {
            try
            {
                await s.UpdateAsync(key, r.Value, Actor(c), r.Reason);
                return Results.NoContent();
            }
            catch (KeyNotFoundException e) { return Results.NotFound(new { error = e.Message }); }
            catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
        });
    }

    // Temporary: read the actor from a header until real auth exists (same as the biller catalog).
    private static Guid Actor(HttpContext c) =>
        Guid.TryParse(c.Request.Headers["X-Admin-Id"], out var id) ? id : Guid.Empty;
}