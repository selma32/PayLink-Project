using System.Globalization;
using System.Net;
using System.Text;
using System.Xml.Linq;
namespace PayLink.Api.Integrations;

public class AquaCoClient
{
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Aq = "http://aquaco.example/water";
    private readonly HttpClient _http;

    public AquaCoClient(HttpClient http) => _http = http;

    public async Task<BillerResult> InquireAsync(string accountNumber, CancellationToken ct = default)
    {
        try
        {
            var r = await SendAsync("GetBillRequest", ct, ("AccountNo", accountNumber));
            if (r is null) return new BillerResult(BillerOutcome.Failed, Reason: "Unreadable biller response");

            var code = Field(r, "ResultCode");

            if (code == "0" &&
                decimal.TryParse(Field(r, "BillAmount"), NumberStyles.Number, CultureInfo.InvariantCulture, out var due))
                return new BillerResult(BillerOutcome.Success, due, "EGP");

            if (code == "AQ-101")
                return new BillerResult(BillerOutcome.NotFound, Reason: "Bill not found");

            return new BillerResult(BillerOutcome.Failed, Reason: Field(r, "ResultText") ?? "Inquiry failed");
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Failed); }
    }

    public async Task<BillerResult> PayAsync(string paymentReference, string accountNumber, decimal amount, CancellationToken ct = default)
    {
        try
        {
            var r = await SendAsync("PayBillRequest", ct,
                ("AccountNo", accountNumber),
                ("PaymentRef", paymentReference),
                ("PaidAmount", amount.ToString("F2", CultureInfo.InvariantCulture)));

            return MapPayResponse(r, amount);
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Timeout); } // biller may have received it
    }

    public async Task<BillerResult> RequeryAsync(string paymentReference, CancellationToken ct = default)
    {
        try
        {
            var r = await SendAsync("QueryPaymentRequest", ct, ("PaymentRef", paymentReference));
            if (r is not null && Field(r, "ResultCode") == "AQ-404")
                return new BillerResult(BillerOutcome.Refused, Reason: "Payment not found at biller");

            return MapPayResponse(r, null);
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Timeout); }
    }

    private static BillerResult MapPayResponse(XElement? r, decimal? amount)
    {
        if (r is null) return new BillerResult(BillerOutcome.Timeout, Reason: "Unclear biller response");

        var code = Field(r, "ResultCode");
        var text = Field(r, "ResultText");
        
        return code switch
        {
            "0" => new BillerResult(BillerOutcome.Success, amount, "EGP", Field(r, "TxnId")),
            null => new BillerResult(BillerOutcome.Timeout, Reason: "Unclear biller response"),
            "AQ-500" => new BillerResult(BillerOutcome.Timeout, Reason: text), // server error: outcome uncertain
            _ => new BillerResult(BillerOutcome.Refused, Reason: text ?? $"AquaCo error {code}")
        };
    }

    // Builds the SOAP envelope, posts it, returns the first element inside soap:Body (or null if unreadable / Fault).
    private async Task<XElement?> SendAsync(string operation, CancellationToken ct, params (string Name, string Value)[] fields)
    {
        var envelope = new XDocument(new XElement(Soap + "Envelope",
            new XAttribute(XNamespace.Xmlns + "soap", Soap),
            new XElement(Soap + "Body",
                new XElement(Aq + operation,
                    fields.Select(f => new XElement(Aq + f.Name, f.Value))))));

        var response = await _http.PostAsync("/aquaco",
            new StringContent(envelope.ToString(), Encoding.UTF8, "text/xml"), ct);

        if (response.StatusCode != HttpStatusCode.OK) return null;

        try
        {
            var doc = XDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return doc.Root?.Element(Soap + "Body")?.Elements().FirstOrDefault(e => e.Name != Soap + "Fault");
        }
        catch (System.Xml.XmlException) { return null; }
    }

    private static string? Field(XElement r, string name) => r.Element(Aq + name)?.Value.Trim();
}