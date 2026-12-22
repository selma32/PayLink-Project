using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Api.Data;
using PayLink.Api.Fraud;

namespace PayLink.Api.Fees;

public class SettingsService(
    AppDbContext db,
    AuditWriter audit,
    IOptions<FeeSettings> feeDefaults,
    IOptions<FraudSettings>? fraudDefaults = null)
{
    // The values an admin may change: (smallest, largest, whole numbers only)
    private static readonly Dictionary<string, (decimal Min, decimal Max, bool Whole)> Rules = new()
    {
        ["fee.ElectricityWaterFixedFee"] = (0m, 1_000m, false),
        ["fee.MobileTopUpPercentage"] = (0m, 1m, false),
        ["fee.MobileTopUpMinimumFee"] = (0m, 1_000m, false),
        ["fee.InternetThreshold"] = (0m, 1_000_000m, false),
        ["fee.InternetFeeAtOrBelowThreshold"] = (0m, 1_000m, false),
        ["fee.InternetFeeAboveThreshold"] = (0m, 1_000m, false),
        ["fee.AgentCommissionPercentage"] = (0m, 1m, false),
        ["limit.MinPayment"] = (0m, 1_000_000m, false),
        ["limit.MaxPayment"] = (0m, 1_000_000m, false),
        ["limit.DailyLimitBasic"] = (0m, 10_000_000m, false),
        ["limit.DailyLimitVerified"] = (0m, 10_000_000m, false),
        ["limit.VelocityMaxPayments"] = (1m, 1_000m, true),
        ["limit.BlockMinutes"] = (1m, 1_440m, true)
    };

    // Every editable setting with its current value (the edit if there is one, else the default).
    public async Task<Dictionary<string, string>> GetAllAsync()
    {
        var overrides = await db.SystemSettings.AsNoTracking()
            .ToDictionaryAsync(s => s.SettingKey, s => s.SettingValue);

        return Rules.Keys.ToDictionary(
            key => key,
            key => overrides.TryGetValue(key, out var value) ? value : DefaultValue(key));
    }

    public async Task UpdateAsync(string key, string value, Guid actorId, string reason)
    {
        if (!Rules.TryGetValue(key, out var rule))
            throw new KeyNotFoundException($"Unknown setting '{key}'.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A reason is required.", nameof(reason));
        if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
            throw new ArgumentException($"'{value}' is not a number.", nameof(value));
        if (number < rule.Min || number > rule.Max)
            throw new ArgumentException($"{key} must be between {rule.Min} and {rule.Max}.", nameof(value));
        if (rule.Whole && number != decimal.Truncate(number))
            throw new ArgumentException($"{key} must be a whole number.", nameof(value));

        Guid? actor = actorId == Guid.Empty ? null : actorId;
        var text = number.ToString(CultureInfo.InvariantCulture);

        var row = await db.SystemSettings.FindAsync(key);
        var oldValue = row?.SettingValue ?? DefaultValue(key);

        if (row is null)
        {
            db.SystemSettings.Add(new SystemSetting
            {
                SettingKey = key,
                SettingValue = text,
                ValueType = rule.Whole ? SettingValueType.Int : SettingValueType.Decimal,
                UpdatedBy = actor,
                UpdatedAt = DateTime.UtcNow
            });
        }
        else
        {
            row.SettingValue = text;
            row.UpdatedBy = actor;
            row.UpdatedAt = DateTime.UtcNow;
        }

        // the edit and its audit record are saved together
        audit.Add(actor, key.StartsWith("fee.") ? "EDIT_FEE" : "EDIT_LIMIT",
            "SystemSetting", key, reason.Trim(), oldValue, text);
        await db.SaveChangesAsync();
    }

    // The fee values to use now: configuration, with the admin's edits on top.
    public FeeSettings LoadFeeSettings()
    {
        var settings = feeDefaults.Value.Clone();
        foreach (var row in Overrides("fee."))
            Apply(settings, row.SettingKey["fee.".Length..], row.SettingValue);
        return settings;
    }

    public FraudSettings LoadFraudSettings()
    {
        var settings = DefaultFraudSettings();
        foreach (var row in Overrides("limit."))
            Apply(settings, row.SettingKey["limit.".Length..], row.SettingValue);
        return settings;
    }

    // A fresh copy of the configured limits, so admin edits never change the shared options object.
    private FraudSettings DefaultFraudSettings()
    {
        var source = fraudDefaults?.Value ?? new FraudSettings();
        return new FraudSettings
        {
            MinPayment = source.MinPayment,
            MaxPayment = source.MaxPayment,
            DailyLimitBasic = source.DailyLimitBasic,
            DailyLimitVerified = source.DailyLimitVerified,
            VelocityMaxPayments = source.VelocityMaxPayments,
            BlockMinutes = source.BlockMinutes
        };
    }

    private List<SystemSetting> Overrides(string prefix)
        => db.SystemSettings.AsNoTracking()
            .Where(s => s.SettingKey.StartsWith(prefix))
            .ToList()
            .Where(s => Rules.ContainsKey(s.SettingKey))
            .ToList();

    private string DefaultValue(string key)
    {
        var name = key[(key.IndexOf('.') + 1)..];
        object source = key.StartsWith("fee.") ? feeDefaults.Value : DefaultFraudSettings();
        var value = source.GetType().GetProperty(name)!.GetValue(source);
        return Convert.ToString(value, CultureInfo.InvariantCulture)!;
    }

    private static void Apply(object target, string propertyName, string raw)
    {
        var property = target.GetType().GetProperty(propertyName)!;
        var number = decimal.Parse(raw, CultureInfo.InvariantCulture);
        property.SetValue(target, Convert.ChangeType(number, property.PropertyType, CultureInfo.InvariantCulture));
    }
}