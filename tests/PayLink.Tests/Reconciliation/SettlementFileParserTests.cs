
using PayLink.Api.Reconciliation;

namespace PayLink.Tests.Reconciliation;

public class SettlementFileParserTests
{
    [Fact]
    public void Parse_WhenJsonContainsOneEntry_ReturnsOneSettlementEntry()
    {
        // Arrange
        var json = """
        {
            "entries": [
                {
                    "paymentReference": "P-123",
                    "amount": 100.00,
                    "paidAt": "2026-12-17T10:30:00Z"
                }
            ]
        }
        """;

        var parser = new SettlementFileParser();

        // Act
        var entries = parser.Parse(json);

        // Assert
        var entry = Assert.Single(entries);

        Assert.Equal("P-123", entry.PaymentReference);
        Assert.Equal(100m, entry.Amount);
        Assert.Equal(
            DateTime.Parse("2026-12-17T10:30:00Z").ToUniversalTime(),
            entry.PaidAt.ToUniversalTime());
    }

    [Fact]
    public void Parse_WhenJsonIsInvalid_ThrowsJsonException()
    {
        // Arrange
        var json = "{ invalid json }";
        var parser = new SettlementFileParser();

        // Act & Assert
        Assert.Throws<System.Text.Json.JsonException>(
            () => parser.Parse(json));
    }
    [Fact]
    public void Parse_WhenEntriesPropertyIsMissing_ThrowsJsonException()
    {
        // Arrange
        var json = """
        {
            "payments": []
        }
        """;

        var parser = new SettlementFileParser();

        // Act & Assert
        Assert.Throws<System.Text.Json.JsonException>(
            () => parser.Parse(json));
    }
    [Fact]
    public void Parse_WhenEntriesArrayIsEmpty_ReturnsEmptyList()
    {
        // Arrange
        var json = """
        {
            "entries": []
        }
        """;

        var parser = new SettlementFileParser();

        // Act
        var entries = parser.Parse(json);

        // Assert
        Assert.Empty(entries);
    }

}
