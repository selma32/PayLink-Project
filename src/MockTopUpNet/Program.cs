using System.Collections.Concurrent;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient();
var app = builder.Build();

var topups = new ConcurrentDictionary<string, TopupRecord>();

app.MapPost("/topups", (TopupRequest r, int? delay, bool? fail, bool? duplicate, IHttpClientFactory factory, ILogger<Program> log) =>
{
    if (string.IsNullOrWhiteSpace(r.CallbackUrl))
        return Results.BadRequest(new { error = "callbackUrl is required" });

    if (r.PhoneNumber == "REFUSE")
        return Results.BadRequest(new { error = "Top-up refused" });

    var created = new TopupRecord(Guid.NewGuid().ToString("N"));
    var isNew = topups.TryAdd(r.Reference, created);
    var rec = isNew ? created : topups[r.Reference];

    if (isNew)
    {
        var finalStatus = (fail == true || r.PhoneNumber == "FAIL") ? "FAILED" : "SUCCESS";
        var times = duplicate == true ? 2 : 1;

        _ = Task.Run(() => SendCallbacksAsync(
            factory, log, rec, r.Reference, r.CallbackUrl, delay ?? 5, finalStatus, times));
    }

    return Results.Accepted($"/topups/{r.Reference}",
        new { topupId = rec.TopupId, status = "ACCEPTED" });
});

// Re-query: ACCEPTED until the callback time has passed, then SUCCESS or FAILED.
app.MapGet("/topups/{reference}", (string reference) =>
    topups.TryGetValue(reference, out var rec)
        ? Results.Ok(new { topupId = rec.TopupId, status = rec.Status })
        : Results.NotFound()
);

app.MapGet("/health", () => Results.Ok("healthy"));

app.Run();

static async Task SendCallbacksAsync(IHttpClientFactory factory, ILogger log, TopupRecord rec,
    string reference, string callbackUrl, int delaySeconds, string finalStatus, int times)
{
    await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
    rec.Status = finalStatus;

    var http = factory.CreateClient();
    for (var i = 1; i <= times; i++)
    {
        try
        {
            var response = await http.PostAsJsonAsync(callbackUrl, new { reference, topupId = rec.TopupId, status = finalStatus });

            log.LogInformation("Callback {N}/{Total} for {Ref} ({Status}) -> HTTP {Code}",
                i, times, reference, finalStatus, (int)response.StatusCode);
        }
        catch (Exception ex)
        {
            log.LogWarning("Callback {N}/{Total} for {Ref} failed: {Message}", i, times, reference, ex.Message);
        }
    }
}

public record TopupRequest(string Reference, string PhoneNumber, decimal Amount, string CallbackUrl);

public class TopupRecord(string topupId)
{
    public string TopupId { get; } = topupId;
    public volatile string Status = "ACCEPTED";
}