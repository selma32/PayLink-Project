using PayLink.Api.Fees;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using PayLink.Api.Data;
using PayLink.Api.Billers;
using PayLink.Api.Accounts;
using PayLink.Api.Payments;
using PayLink.Api.Reconciliation;
using PayLink.Api.Integrations;
using PayLink.Api.Notifications;
using PayLink.Api.Events;
using PayLink.Api.Fraud;


var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);

builder.Services.AddValidation();
builder.Services.AddScoped<BillerCatalogService>();
builder.Services.AddScoped<BillerCatalogQueryService>();
builder.Services.AddScoped<BillerAdapterFactory>();
builder.Services.AddScoped<PaymentSearchService>();
builder.Services.AddScoped<IRegistrationService, RegistrationService>();
builder.Services.AddScoped<IWalletQueryService, WalletQueryService>();
builder.Services.AddScoped<IVerificationService, VerificationService>();
builder.Services.AddScoped<IRefundService, RefundService>();
builder.Services.AddScoped<IAccountBlocker, AccountBlocker>();

//ElectroCo
builder.Services.Configure<ElectroCoOptions>(builder.Configuration.GetSection("Billers:ElectroCo"));
builder.Services.AddTransient<ElectroCoSigningHandler>();
builder.Services.AddHttpClient<ElectroCoClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Billers:ElectroCo:BaseUrl"]!);
    client.Timeout = TimeSpan.FromSeconds(10);
}).AddHttpMessageHandler<ElectroCoSigningHandler>();
builder.Services.AddScoped<IBillerAdapter, ElectroCoAdapter>();
builder.Services.AddScoped<ITopupService, TopupService>();

//AquaCo
builder.Services.AddHttpClient<AquaCoClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Billers:AquaCo:BaseUrl"]!);
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddScoped<IBillerAdapter, AquaCoAdapter>();

//TopUpNet
builder.Services.AddScoped<TopUpNetCallbackHandler>();
builder.Services.Configure<TopUpNetOptions>(builder.Configuration.GetSection("TopUpNet"));
builder.Services.AddHttpClient<TopUpNetClient>(client =>
{
    client.BaseAddress = new Uri(
        builder.Configuration["TopUpNet:BaseUrl"]!);

    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddScoped<ITopupService, TopupService>();
builder.Services.AddScoped<IBillerAdapter, TopUpNetAdapter>();
builder.Services.AddBillerAdapters();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();
builder.Services.AddScoped<PaymentOrchestrator>();
builder.Services.AddScoped<DailyPaymentReportService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<IBillerPayer, PayLink.Api.Payments.BillerPayer>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<PaymentRequeryScheduler>();
builder.Services.Configure<BillerCatalogOptions>(builder.Configuration.GetSection("BillerCatalog"));
builder.Services.Configure<FraudSettings>(
    builder.Configuration.GetSection("Fraud"));
builder.Services.AddScoped<FraudHandler>(sp =>
    FraudChainBuilder.Build(
        sp.GetRequiredService<IOptions<FraudSettings>>().Value,
        sp.GetRequiredService<IAccountBlocker>()));
builder.Services.Configure<BillerCatalogOptions>(
    builder.Configuration.GetSection("BillerCatalog"));
builder.Services.AddScoped<AuditWriter>();
builder.Services.AddScoped<IWalletService, WalletService>();
builder.Services.AddScoped<ReconciliationService>();
builder.Services.AddScoped<ReconciliationProcessor>();

builder.Services.AddScoped<SettlementFileParser>();
builder.Services.AddScoped<SettlementFileService>();

builder.Services.AddScoped<IServiceLookup>(sp => sp.GetRequiredService<BillerCatalogService>());


builder.Services.AddScoped<IFraudContextProvider, FraudContextProvider>();
builder.Services.Configure<FraudSettings>(
    builder.Configuration.GetSection("Fraud"));

builder.Services.AddScoped<FraudHandler>(sp =>
    FraudChainBuilder.Build(
        sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<FraudSettings>>().Value,
        sp.GetRequiredService<IAccountBlocker>()));
builder.Services.Configure<FeeSettings>(builder.Configuration.GetSection("Fees"));

builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped(_ => new NotificationRetryService(
    [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)],
    Thread.Sleep));
builder.Services.AddScoped<NotificationQueryService>();
builder.Services.AddScoped<INotificationSender, SmsSender>();
builder.Services.AddScoped<INotificationSender, PushSender>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<FeeCalculator>(sp =>
    new FeeCalculator(sp.GetRequiredService<SettingsService>().LoadFeeSettings()));
builder.Services.AddScoped<CommissionService>();
builder.Services.AddSingleton<InProcessEventBus>();
builder.Services.AddSingleton<IEventPublisher>(sp => sp.GetRequiredService<InProcessEventBus>());
builder.Services.AddScoped<IPaymentNotifier, EventPaymentNotifier>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<PaymentEventProcessor>();
builder.Services.AddHostedService<PaymentEventConsumer>();
// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddSingleton(TimeProvider.System);

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}
app.MapBillerCatalogCustomer();
app.MapRefundEndpoints();
app.MapBillerCatalogAdmin();
app.MapFeeAdmin();
app.MapReconciliationAdmin();
app.MapNotificationAdmin();
app.MapTopUpNetCallback();
app.MapPaymentInquiryEndpoints();
app.MapPaymentEndpoints();
app.MapDailyPaymentReportEndpoints();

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
app.MapPost("/api/accounts/register",
    async (RegisterRequest request, IRegistrationService service) =>
    {
        try
        {
            var result = await service.RegisterAsync(request);

            return Results.Created(
                $"/api/accounts/{result.CustomerId}",
                result);
        }
        catch (AccountValidationException ex)
        {
            return Results.BadRequest(ex.Errors);
        }
        catch (AccountConflictException ex)
        {
            return Results.Conflict(new { message = ex.Message });
        }
    });
app.MapGet("/support/payments/{reference}", async (string reference, PaymentSearchService search) =>
{
    var details = await search.FindByReferenceAsync(reference);
    return details is null
        ? Results.NotFound(new { message = "No payment was found with this reference." })
        : Results.Ok(details);
});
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


// Simulated login: the caller says who they are in a header. A real system would use a token.
static bool TryGetCaller(HttpRequest http, out Guid caller)
    => Guid.TryParse(http.Headers["X-User-Id"].ToString(), out caller);

app.MapGet("/api/customers/{customerId:guid}/wallet",
    async (Guid customerId, HttpRequest http, IWalletQueryService wallets) =>
{
    if (!TryGetCaller(http, out var caller)) return Results.StatusCode(StatusCodes.Status401Unauthorized);
    if (caller != customerId) return Results.StatusCode(StatusCodes.Status403Forbidden);   // US-3 scenario 5

    var summary = await wallets.GetSummaryAsync(customerId);
    if (summary is null) return Results.NotFound(new { error = "This customer has no wallet." });

    // two decimal places as text: JSON numbers would drop the trailing zero (147.5)
    return Results.Ok(new
    {
        walletId = summary.WalletId,
        currency = summary.Currency,
        available = summary.Available.ToString("F2", CultureInfo.InvariantCulture),
        held = summary.Held.ToString("F2", CultureInfo.InvariantCulture)
    });
});

app.MapGet("/api/customers/{customerId:guid}/transactions",
    async (Guid customerId, int? limit, HttpRequest http, IWalletQueryService wallets) =>
{
    if (!TryGetCaller(http, out var caller)) return Results.StatusCode(StatusCodes.Status401Unauthorized);
    if (caller != customerId) return Results.StatusCode(StatusCodes.Status403Forbidden);

    var lines = await wallets.GetHistoryAsync(customerId, limit ?? 50);
    return Results.Ok(lines.Select(l => new
    {
        l.CreatedAt,
        l.Type,
        l.Bucket,
        amount = l.Amount.ToString("F2", CultureInfo.InvariantCulture),
        l.PaymentReference,
        l.Status
    }));
});

static IResult ToResult(VerificationException ex) => ex.Kind switch
{
    VerificationError.NotFound => Results.NotFound(new { error = ex.Message }),
    VerificationError.Forbidden => Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status403Forbidden),
    VerificationError.AlreadyVerified or VerificationError.AlreadyReviewed => Results.Conflict(new { error = ex.Message }),
    _ => Results.BadRequest(new { error = ex.Message })
};

static object Describe(VerificationRequestInfo i) => new
{
    requestId = i.RequestId,
    status = i.Status.ToString(),
    reason = i.Reason,
    requestedAt = i.RequestedAt,
    reviewedAt = i.ReviewedAt
};

// the customer asks to be verified
app.MapPost("/api/customers/{customerId:guid}/verification-requests",
    async (Guid customerId, HttpRequest http, IVerificationService verification) =>
{
    if (!TryGetCaller(http, out var caller)) return Results.StatusCode(StatusCodes.Status401Unauthorized);
    if (caller != customerId) return Results.StatusCode(StatusCodes.Status403Forbidden);
    try { return Results.Ok(Describe(await verification.RequestAsync(customerId))); }
    catch (VerificationException ex) { return ToResult(ex); }
});

// the customer reads the answer (and the reason if it was rejected)
app.MapGet("/api/customers/{customerId:guid}/verification-requests/latest",
    async (Guid customerId, HttpRequest http, IVerificationService verification) =>
{
    if (!TryGetCaller(http, out var caller)) return Results.StatusCode(StatusCodes.Status401Unauthorized);
    if (caller != customerId) return Results.StatusCode(StatusCodes.Status403Forbidden);
    var latest = await verification.GetLatestAsync(customerId);
    return latest is null ? Results.NotFound(new { error = "No request yet." }) : Results.Ok(Describe(latest));
});

// the admin approves or rejects
app.MapPost("/api/verification-requests/{requestId:guid}/approve",
    async (Guid requestId, ReviewBody body, HttpRequest http, IVerificationService verification) =>
{
    if (!TryGetCaller(http, out var admin)) return Results.StatusCode(StatusCodes.Status401Unauthorized);
    try { await verification.ApproveAsync(requestId, admin, body.Reason ?? ""); return Results.Ok(new { requestId, status = "Approved" }); }
    catch (VerificationException ex) { return ToResult(ex); }
});

app.MapPost("/api/verification-requests/{requestId:guid}/reject",
    async (Guid requestId, ReviewBody body, HttpRequest http, IVerificationService verification) =>
{
    if (!TryGetCaller(http, out var admin)) return Results.StatusCode(StatusCodes.Status401Unauthorized);
    try { await verification.RejectAsync(requestId, admin, body.Reason ?? ""); return Results.Ok(new { requestId, status = "Rejected" }); }
    catch (VerificationException ex) { return ToResult(ex); }
});
app.Run();


record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}
