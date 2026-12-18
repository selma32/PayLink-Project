using PayLink.Api.Fees;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Billers;
using PayLink.Api.Accounts;
using PayLink.Api.Integrations;
using PayLink.Api.Payments;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddValidation();
builder.Services.AddScoped<BillerCatalogService>();
builder.Services.AddScoped<BillerCatalogQueryService>();
builder.Services.AddHttpClient<ElectroCoClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Billers:ElectroCo:BaseUrl"]!);
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddScoped<IBillerAdapter, ElectroCoAdapter>();
builder.Services.AddScoped<BillerAdapterFactory>();
builder.Services.AddScoped<ITopupService, TopupService>();


builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddScoped<AuditWriter>();
builder.Services.AddScoped<IWalletService, WalletService>();

builder.Services.Configure<FeeSettings>(
    builder.Configuration.GetSection("Fees"));

builder.Services.AddScoped<FeeCalculator>(serviceProvider =>
{
    var settings = serviceProvider
        .GetRequiredService<IOptionsMonitor<FeeSettings>>()
        .CurrentValue;

    return new FeeCalculator(settings);
});

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();
app.MapBillerCatalogCustomer();
app.MapBillerCatalogAdmin();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

var summaries = new[]
{
    "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
};

app.MapGet("/weatherforecast", () =>
{
    var forecast = Enumerable.Range(1, 5).Select(index =>
        new WeatherForecast
        (
            DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
            Random.Shared.Next(-20, 55),
            summaries[Random.Shared.Next(summaries.Length)]
        ))
        .ToArray();
    return forecast;
})
.WithName("GetWeatherForecast");

app.MapGet("/health", () => Results.Ok("healthy"));
app.MapGet("/test/electroco/{meterNumber}", async (
    string meterNumber,
    ElectroCoClient client) =>
{
    var result = await client.InquireAsync(meterNumber);
    return Results.Ok(result);
});

app.MapPost("/api/topups", async (TopupApiRequest body, HttpRequest http, ITopupService topups) =>
{
    var key = http.Headers["Idempotency-Key"].ToString();
    try
    {
        var result = await topups.TopUpAsync(new TopupRequest(
            body.CustomerId, body.Source, body.Amount, key, body.AgentId, body.CardNumber));
        return Results.Ok(result);
    }
    catch (TopupValidationException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (IdempotencyConflictException ex) { return Results.Conflict(new { error = ex.Message }); }
});


app.Run();


record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}
