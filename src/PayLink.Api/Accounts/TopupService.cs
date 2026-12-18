using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Payments;

namespace PayLink.Api.Accounts;

public record TopupRequest(Guid CustomerId, TopupSourceType Source, decimal Amount,
    string IdempotencyKey, Guid? AgentId = null, string? CardNumber = null);

public record TopupResult(Guid TopupId,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] TopupStatus Status,
    string? DeclineReason);

// What the web endpoint receives. The idempotency key comes in a header, not in the body.
public record TopupApiRequest(Guid CustomerId,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] TopupSourceType Source,
    decimal Amount, Guid? AgentId, string? CardNumber);

public class TopupValidationException : Exception
{
    public TopupValidationException(string message) : base(message) { }
}

public interface ITopupService
{
    Task<TopupResult> TopUpAsync(TopupRequest request);
}

public class TopupService : ITopupService
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;

    public TopupService(AppDbContext db, AuditWriter audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<TopupResult> TopUpAsync(TopupRequest r)
    {
        // checks that need no database
        if (string.IsNullOrWhiteSpace(r.IdempotencyKey))
            throw new TopupValidationException("An idempotency key is required.");
        if (decimal.Round(r.Amount, 2) != r.Amount)
            throw new TopupValidationException("The amount cannot have more than two decimal places.");
        if (r.Source == TopupSourceType.AgentCash && r.AgentId is null)
            throw new TopupValidationException("An agent cash top-up needs an agent.");
        if (r.Source == TopupSourceType.SimulatedCard && r.AgentId is not null)
            throw new TopupValidationException("A card top-up cannot have an agent.");

        var walletId = await _db.Wallets
            .Where(w => w.UserId == r.CustomerId && w.WalletType == WalletType.Customer)
            .Select(w => (Guid?)w.Id)
            .FirstOrDefaultAsync()
            ?? throw new TopupValidationException("This customer has no wallet.");

        var hash = Hash(walletId, r);

        return await WalletTransactions.RunLockedAsync(_db, walletId, async () =>
        {
            // the same key again: return the first result, or refuse if the data changed
            var existing = await _db.Topups.AsNoTracking()
                .FirstOrDefaultAsync(t => t.WalletId == walletId && t.IdempotencyKey == r.IdempotencyKey);
            if (existing is not null)
            {
                if (existing.RequestHash != hash) throw new IdempotencyConflictException();
                return new TopupResult(existing.Id, existing.Status, existing.DeclineReason);
            }

            if (r.AgentId is not null && !await _db.Users.AnyAsync(u =>
                    u.Id == r.AgentId && u.Role == UserRole.Agent && u.Status == AccountStatus.Active))
                throw new TopupValidationException("The agent does not exist or is not active.");

            var minimum = await SettingAsync("min_topup", 10m);
            if (r.Amount < minimum)
                throw new TopupValidationException($"The minimum top-up is {minimum:F2} EGP.");

            var dailyLimit = await SettingAsync("daily_topup_limit", 30000m);
            var (dayStart, dayEnd) = CairoDay.Containing(DateTime.UtcNow);
            var today = await _db.Topups
                .Where(t => t.WalletId == walletId && t.Status == TopupStatus.Success
                            && t.CreatedAt >= dayStart && t.CreatedAt < dayEnd)
                .SumAsync(t => (decimal?)t.Amount) ?? 0m;
            if (today + r.Amount > dailyLimit)
                throw new TopupValidationException("Daily top-up limit exceeded.");

            var declined = r.Source == TopupSourceType.SimulatedCard && IsDeclined(r.CardNumber);
            var topup = new Topup
            {
                Id = Guid.NewGuid(),
                WalletId = walletId,
                SourceType = r.Source,
                AgentId = r.AgentId,
                Amount = r.Amount,
                Status = declined ? TopupStatus.Declined : TopupStatus.Success,
                DeclineReason = declined ? "Card declined" : null,
                IdempotencyKey = r.IdempotencyKey,
                RequestHash = hash
            };
            _db.Topups.Add(topup);

            if (!declined)
            {
                var fundingWalletId = await WalletTransactions
                    .GetOrCreateSystemWalletAsync(_db, WalletType.ExternalFunding, null);
                var txId = Guid.NewGuid();
                AddEntry(txId, walletId, topup.Id, BalanceBucket.Available, r.Amount);
                AddEntry(txId, fundingWalletId, topup.Id, BalanceBucket.Available, -r.Amount);

                var source = r.Source == TopupSourceType.AgentCash ? "agent cash" : "simulated card";
                var amountText = r.Amount.ToString("F2", CultureInfo.InvariantCulture);
                _audit.Add(r.AgentId ?? r.CustomerId, "TOP_UP", "LedgerTransaction", txId.ToString(),
                    $"Top-up of {amountText} EGP by {source}", newValue: amountText);
            }

            return new TopupResult(topup.Id, topup.Status, topup.DeclineReason);
        });
    }

    // Simulated card rule for testing: card numbers ending in 0002 are declined. The number is never saved.
    private static bool IsDeclined(string? cardNumber)
        => cardNumber is not null && cardNumber.EndsWith("0002", StringComparison.Ordinal);

    private void AddEntry(Guid transactionId, Guid walletId, Guid topupId, BalanceBucket bucket, decimal amount)
        => _db.LedgerEntries.Add(new LedgerEntry
        {
            TransactionId = transactionId,
            WalletId = walletId,
            TopupId = topupId,
            EntryType = LedgerEntryType.TopUp,
            Bucket = bucket,
            Amount = amount
        });

    // Reads a number from system_settings. If the row is missing, the default applies.
    private async Task<decimal> SettingAsync(string key, decimal fallback)
    {
        var text = await _db.SystemSettings.AsNoTracking()
            .Where(s => s.SettingKey == key).Select(s => s.SettingValue).FirstOrDefaultAsync();
        return text is not null && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var v)
            ? v : fallback;
    }

    private static string Hash(Guid walletId, TopupRequest r)
    {
        var data = string.Join("|", walletId, r.Source,
            r.Amount.ToString("F2", CultureInfo.InvariantCulture), r.AgentId);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data)));
    }
}