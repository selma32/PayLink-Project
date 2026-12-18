namespace PayLink.Api.Payments;

// Handles daily payment report requests using Egypt local time.
public class DailyPaymentReportService
{
    private readonly IPaymentRepository _repository;

    public DailyPaymentReportService(IPaymentRepository repository)
    {
        _repository = repository;
    }

    // Generates payment totals for the requested date in Egypt.
    public async Task<DailyPaymentTotals> GetDailyTotalsAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        // Get Egypt's time zone on Windows or Linux.
        TimeZoneInfo egyptTimeZone;

        try
        {
            egyptTimeZone = TimeZoneInfo.FindSystemTimeZoneById(
                "Egypt Standard Time");
        }
        catch (TimeZoneNotFoundException)
        {
            egyptTimeZone = TimeZoneInfo.FindSystemTimeZoneById(
                "Africa/Cairo");
        }

        // Define the beginning and end of the requested local day.
        var localStart = date.ToDateTime(
            TimeOnly.MinValue,
            DateTimeKind.Unspecified);

        var localEnd = date.AddDays(1).ToDateTime(
            TimeOnly.MinValue,
            DateTimeKind.Unspecified);

        // Convert the local date boundaries to UTC.
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(
            localStart,
            egyptTimeZone);

        var endUtc = TimeZoneInfo.ConvertTimeToUtc(
            localEnd,
            egyptTimeZone);

        // Retrieve the aggregated totals from the repository.
        return await _repository.GetDailyTotalsAsync(
            startUtc,
            endUtc,
            cancellationToken);
    }
}