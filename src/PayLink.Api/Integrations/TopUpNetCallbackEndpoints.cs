
namespace PayLink.Api.Integrations;

public static class TopUpNetCallbackEndpoints
{
    public static void MapTopUpNetCallback(this WebApplication app)
    {
        app.MapPost("/api/callbacks/topupnet", async (
            TopUpNetCallback callback, TopUpNetCallbackHandler handler, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(callback.Reference) || (!callback.IsSuccess && !callback.IsFailed))
                return Results.BadRequest(new { error = "reference and a status of SUCCESS or FAILED are required" });

            var result = await handler.HandleAsync(callback, ct);

            // Duplicates and conflicts get 200 on purpose: they are logged and ignored, and the
            // biller should stop calling. Only an unknown reference is a 404.
            return result == CallbackResult.NotFound
                ? Results.NotFound(new { result = result.ToString() })
                : Results.Ok(new { result = result.ToString() });
        }).WithTags("Callbacks");
    }
}
