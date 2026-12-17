var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/bills/{meterNumber}", async (string meterNumber, decimal? amount, int? delay) =>
{
    if (meterNumber == "TIMEOUT")
    {
        await Task.Delay(TimeSpan.FromSeconds(11));
    }
    else if (delay is > 0)
    {
        await Task.Delay(TimeSpan.FromSeconds(delay.Value));
    }

    return Results.Ok(new BillResponse(meterNumber, amount ?? 350.00m, "EGP"));
});

app.Run();

public record BillResponse(string MeterNumber, decimal Amount, string Currency);