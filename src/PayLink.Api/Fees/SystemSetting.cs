namespace PayLink.Api.Data;

public enum SettingValueType { Decimal, Int, String }

public class SystemSetting
{
    public string SettingKey { get; set; } = "";   // daily_limit_BASIC, min_payment, velocity_max, ...
    public string SettingValue { get; set; } = "";
    public SettingValueType ValueType { get; set; }
    public string? Description { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}