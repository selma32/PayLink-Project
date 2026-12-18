namespace PayLink.Api.Data;

public static class CairoDay
{
    private static readonly TimeZoneInfo Cairo = Find();

    private static TimeZoneInfo Find()
    {
        foreach (var id in new[] { "Africa/Cairo", "Egypt Standard Time" })   // Linux name, then Windows name
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
        }
        return TimeZoneInfo.Utc;
    }

    // The Cairo-time day that contains 'utcNow', as a UTC range: from StartUtc up to (not including) EndUtc.
    public static (DateTime StartUtc, DateTime EndUtc) Containing(DateTime utcNow)
    {
        var offset = Cairo.GetUtcOffset(utcNow);
        var localNow = utcNow + offset;
        var startUtc = DateTime.SpecifyKind(localNow.Date - offset, DateTimeKind.Utc);
        return (startUtc, startUtc.AddDays(1));
    }
}