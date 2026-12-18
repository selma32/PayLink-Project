var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var payments = new System.Collections.Concurrent.ConcurrentDictionary<string, PaymentRecord>();

app.MapPost("/payments", async (PaymentRequest r, int? delay, bool? fail) =>
{
    if (delay is > 0) await Task.Delay(TimeSpan.FromSeconds(delay.Value));
    if (fail == true || r.MeterNumber == "REFUSE")
        return Results.BadRequest(new { error = "Payment refused" });

    var rec = payments.GetOrAdd(r.Reference, _ => new PaymentRecord(Guid.NewGuid().ToString("N"), "PAID"));
    return Results.Ok(new { receiptId = rec.ReceiptId, status = rec.Status });
});

app.MapGet("/payments/{reference}", (string reference) =>
    payments.TryGetValue(reference, out var rec)
        ? Results.Ok(new { receiptId = rec.ReceiptId, status = rec.Status })
        : Results.NotFound()
);

app.Run();

public record PaymentRequest(string Reference, string MeterNumber, decimal Amount);
public record PaymentRecord(string ReceiptId, string Status);