using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var secret = app.Configuration["Signing:Secret"] ?? "dev-electroco-secret";

// account -> amount due in piasters
var bills = new ConcurrentDictionary<string, long> { ["12345"] = 35000, ["67890"] = 12050 };
var payments = new ConcurrentDictionary<string, PaymentRecord>();

app.Use(async (ctx, next) =>
{
    if (!ctx.Request.Path.StartsWithSegments("/v2")) { await next(); return; }

    ctx.Request.EnableBuffering();
    string body;
    using (var reader = new StreamReader(ctx.Request.Body, Encoding.UTF8, leaveOpen: true))
        body = await reader.ReadToEndAsync();
    ctx.Request.Body.Position = 0;

    var timestamp = ctx.Request.Headers["X-Timestamp"].ToString();
    var signature = ctx.Request.Headers["X-Signature"].ToString();
    var data = $"{ctx.Request.Method}\n{ctx.Request.Path.ToUriComponent()}{ctx.Request.QueryString}\n{timestamp}\n{body}";
    var expected = Convert.ToHexString(HMACSHA256.HashData(
        Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(data)));

    var fresh = long.TryParse(timestamp, out var t)
        && Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - t) <= 300;
    var valid = fresh && CryptographicOperations.FixedTimeEquals(
        Encoding.UTF8.GetBytes(signature.ToUpperInvariant()), Encoding.UTF8.GetBytes(expected));

    if (!valid)
    {
        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await ctx.Response.WriteAsJsonAsync(new { error = "invalid signature" });
        return;
    }
    await next();
});

app.MapGet("/v2/bills/{meterNo}", (string meterNo) =>
    bills.TryGetValue(meterNo, out var due)
        ? Results.Ok(new { meter_no = meterNo, amount_due_piasters = due, currency_code = "EGP" })
        : Results.NotFound());


app.MapPost("/v2/payments", async (PaymentRequestV2 r, int? delay, bool? fail) =>
{
    if (delay is > 0) await Task.Delay(TimeSpan.FromSeconds(delay.Value));

    if (fail == true || r.MeterNo == "REFUSE")
        return Results.BadRequest(new { error = "Payment refused" });

    var rec = payments.GetOrAdd(r.PaymentRef, _ => new PaymentRecord(Guid.NewGuid().ToString("N"), "PAID"));
    return Results.Ok(new { receipt_no = rec.ReceiptNo, payment_status = rec.Status });
});

app.MapGet("/v2/payments/{reference}", (string reference) =>
    payments.TryGetValue(reference, out var rec)
        ? Results.Ok(new { receipt_no = rec.ReceiptNo, payment_status = rec.Status })
        : Results.NotFound());

app.MapGet("/health", () => Results.Ok("healthy"));

app.Run();

public record PaymentRequestV2(
    [property: JsonPropertyName("payment_ref")] string PaymentRef,
    [property: JsonPropertyName("meter_no")] string MeterNo,
    [property: JsonPropertyName("amount_piasters")] long AmountPiasters);

public record PaymentRequest(string Reference, string MeterNumber, decimal Amount);
public record PaymentRecord(string ReceiptNo, string Status);