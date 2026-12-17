
using System.Text.Json;

namespace PayLink.Api.Reconciliation;

public class SettlementFileParser
{
    public IReadOnlyList<SettlementEntry> Parse(string json)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        var fileContent =
            JsonSerializer.Deserialize<SettlementFileContent>(json, options);

        if (fileContent?.Entries == null)
        {
            throw new JsonException(
                "Settlement file must contain an entries array.");
        }

        return fileContent.Entries.Select(entry => new SettlementEntry
        {
            PaymentReference = entry.PaymentReference,
            Amount = entry.Amount,
            PaidAt = entry.PaidAt
        }).ToList();
    }

    private class SettlementFileContent
    {
        public List<SettlementEntryData>? Entries { get; set; }
    }

    private class SettlementEntryData
    {
        public string PaymentReference { get; set; } = "";
        public decimal Amount { get; set; }
        public DateTime PaidAt { get; set; }
    }
}
