using System.Globalization;
using System.Net;
using System.Text;
using System.Xml.Linq;
namespace PayLink.Api.Integrations;


public class AquaCoClient
{
    private readonly HttpClient _http;
    private const string SuccessCode = "00";

    public AquaCoClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<BillerResult> InquireAsync(string accountNumber, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.GetAsync($"bill?AccountNo={Uri.EscapeDataString(accountNumber)}", ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return new BillerResult(BillerOutcome.NotFound, Reason: "Bill not found");

            if (!response.IsSuccessStatusCode)
                return new BillerResult(BillerOutcome.Failed, Reason: $"HTTP {(int)response.StatusCode}");

            var xml = TryParse(await response.Content.ReadAsStringAsync(ct));
            var amount = xml?.Root?.Element("AmountDue")?.Value;

            return decimal.TryParse(amount, NumberStyles.Number, CultureInfo.InvariantCulture, out var due)
                ? new BillerResult(BillerOutcome.Success, due, "EGP")
                : new BillerResult(BillerOutcome.Failed, Reason: "Unreadable bill response");
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Failed); }
    }

    public async Task<BillerResult> PayAsync(string paymentReference, string accountNumber, decimal amount, CancellationToken ct = default)
    {
        try
        {
            var body = new XElement("PayRequest",
                new XElement("Ref", paymentReference),
                new XElement("AccountNo", accountNumber),
                new XElement("Amount", amount.ToString("F2", CultureInfo.InvariantCulture)));

            var response = await _http.PostAsync("/pay",
                new StringContent(body.ToString(), Encoding.UTF8, "application/xml"), ct);

            if ((int)response.StatusCode >= 500)
                return new BillerResult(BillerOutcome.Timeout, Reason: $"HTTP {(int)response.StatusCode}");

            return MapPayResponse(TryParse(await response.Content.ReadAsStringAsync(ct)), amount);
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Failed); }
    }

    public async Task<BillerResult> RequeryAsync(string paymentReference, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.GetAsync($"/pay/{Uri.EscapeDataString(paymentReference)}", ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
                return new BillerResult(BillerOutcome.Refused, Reason: "Payment not found at biller");

            if (!response.IsSuccessStatusCode)
                return new BillerResult(BillerOutcome.Timeout, Reason: $"HTTP {(int)response.StatusCode}");

            return MapPayResponse(TryParse(await response.Content.ReadAsStringAsync(ct)), null);
        }
        catch (OperationCanceledException) { return new BillerResult(BillerOutcome.Timeout); }
        catch (HttpRequestException) { return new BillerResult(BillerOutcome.Failed); }
    }

    private static BillerResult MapPayResponse(XDocument? xml, decimal? amount)
    {
        var code = xml?.Root?.Element("Code")?.Value;
        return code switch
        {
            SuccessCode => new BillerResult(BillerOutcome.Success, amount, "EGP", xml!.Root!.Element("ReceiptNo")?.Value),
            "101" => new BillerResult(BillerOutcome.Refused, Reason: "Invalid account number"),
            "102" => new BillerResult(BillerOutcome.Refused, Reason: "Amount is above the bill amount"),
            "103" => new BillerResult(BillerOutcome.Refused, Reason: "Bill already paid"),
            null => new BillerResult(BillerOutcome.Timeout, Reason: "Unclear biller response"),
            _ => new BillerResult(BillerOutcome.Refused, Reason: $"AquaCo error {code}")
        };
    }

    private static XDocument? TryParse(string text)
    {
        try
        {
            return XDocument.Parse(text);
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }
}