using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

XNamespace soap = "http://schemas.xmlsoap.org/soap/envelope/";
XNamespace aq = "http://aquaco.example/water";

// Test data: account number -> bill amount.
var bills = new ConcurrentDictionary<string, decimal>
{
    ["W-1001"] = 120.75m,
    ["W-1002"] = 80.00m,
    ["W-1003"] = 450.00m
};
var payments = new ConcurrentDictionary<string, PaidRecord>();   // by PaymentRef (same ref twice = same result)
var paidAccounts = new ConcurrentDictionary<string, string>();   // account -> PaymentRef that paid it

// puts body inside soap:Body inside soap:Envelop
IResult Envelope(XElement body) =>
    Results.Content(
        new XDocument(new XElement(soap + "Envelope",
            new XAttribute(XNamespace.Xmlns + "soap", soap),
            new XElement(soap + "Body", body))).ToString(),
        "text/xml", Encoding.UTF8);

XElement Result(string name, string code, string text, params XElement[] extra) =>
    new(aq + name,
        new XElement(aq + "ResultCode", code),
        new XElement(aq + "ResultText", text),
        extra);

IResult Fault(string code, string text) =>
    Results.Content(
        new XDocument(new XElement(soap + "Envelope",
            new XAttribute(XNamespace.Xmlns + "soap", soap),
            new XElement(soap + "Body",
                new XElement(soap + "Fault",
                    new XElement("faultcode", code),
                    new XElement("faultstring", text))))).ToString(),
        "text/xml", Encoding.UTF8, statusCode: 500);

string? Field(XElement op, string name) => op.Element(aq + name)?.Value.Trim();

app.MapPost("/aquaco", async (HttpRequest req, int? delay, bool? fail) =>
{
    // AquaCo is slow: 2 to 4 seconds unless the test asks for a specific delay.
    var seconds = delay ?? Random.Shared.Next(2, 5);
    await Task.Delay(TimeSpan.FromSeconds(seconds), req.HttpContext.RequestAborted);

    XElement? op;
    try
    {
        var doc = await XDocument.LoadAsync(req.Body, LoadOptions.None, req.HttpContext.RequestAborted);
        op = doc.Root?.Element(soap + "Body")?.Elements().FirstOrDefault();
    }
    catch (XmlException) { op = null; }

    if (op is null) return Fault("Client", "Malformed SOAP request");
    if (fail == true) return Envelope(Result(op.Name.LocalName.Replace("Request", "Response"), "AQ-500", "Internal service error"));

    switch (op.Name.LocalName)
    {
        case "GetBillRequest":
            {
                var account = Field(op, "AccountNo") ?? "";

                if (!bills.TryGetValue(account, out var amount))
                    return Envelope(Result("GetBillResponse", "AQ-101", "Account not found"));

                if (paidAccounts.ContainsKey(account))
                    return Envelope(Result("GetBillResponse", "AQ-301", "Bill already paid"));

                return Envelope(Result("GetBillResponse", "0", "OK",
                    new XElement(aq + "AccountNo", account),
                    new XElement(aq + "BillAmount", amount.ToString("F2", CultureInfo.InvariantCulture)),
                    new XElement(aq + "Currency", "EGP")));
            }

        case "PayBillRequest":
            {
                var account = Field(op, "AccountNo") ?? "";
                var paymentRef = Field(op, "PaymentRef") ?? "";

                if (paymentRef == "" || !decimal.TryParse(Field(op, "PaidAmount"), NumberStyles.Number,
                        CultureInfo.InvariantCulture, out var paidAmount))
                    return Envelope(Result("PayBillResponse", "AQ-400", "Missing or invalid field"));

                // Same PaymentRef again: return the first result, never pay twice.
                if (payments.TryGetValue(paymentRef, out var existing))
                    return Envelope(Result("PayBillResponse", "0", "OK", new XElement(aq + "TxnId", existing.TxnId)));

                if (account == "REFUSE")
                    return Envelope(Result("PayBillResponse", "AQ-302", "Account suspended"));

                if (!bills.TryGetValue(account, out var billAmount))
                    return Envelope(Result("PayBillResponse", "AQ-101", "Account not found"));

                if (paidAccounts.ContainsKey(account))
                    return Envelope(Result("PayBillResponse", "AQ-301", "Bill already paid"));
                    
                if (paidAmount > billAmount)
                    return Envelope(Result("PayBillResponse", "AQ-201", "Payment exceeds bill amount"));

                var record = new PaidRecord(Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(), paidAmount);
                payments[paymentRef] = record;
                paidAccounts[account] = paymentRef;
                return Envelope(Result("PayBillResponse", "0", "OK", new XElement(aq + "TxnId", record.TxnId)));
            }

        case "QueryPaymentRequest":
            {
                var paymentRef = Field(op, "PaymentRef") ?? "";
                return payments.TryGetValue(paymentRef, out var rec)
                    ? Envelope(Result("QueryPaymentResponse", "0", "OK",
                        new XElement(aq + "Status", "PAID"),
                        new XElement(aq + "TxnId", rec.TxnId)))
                    : Envelope(Result("QueryPaymentResponse", "AQ-404", "Payment not found"));
            }

        default:
            return Fault("Client", $"Unknown operation {op.Name.LocalName}");
    }
});

app.MapGet("/health", () => Results.Ok("healthy"));

app.Run();

public record PaidRecord(string TxnId, decimal Amount);