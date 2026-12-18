using PayLink.Api.Fees;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Accounts;
using PayLink.Api.Billers;
using PayLink.Api.Payments;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddValidation();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.Configure<BillerCatalogOptions>(
    builder.Configuration.GetSection("BillerCatalog"));
builder.Services.AddScoped<AuditWriter>();
builder.Services.AddScoped<IWalletService, WalletService>();
builder.Services.AddScoped<BillerCatalogService>();

builder.Services.AddScoped<IServiceLookup>(sp =>
    sp.GetRequiredService<BillerCatalogService>());


builder.Services.AddScoped<IFraudContextProvider, FraudContextProvider>();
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
app.Run();

record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}
