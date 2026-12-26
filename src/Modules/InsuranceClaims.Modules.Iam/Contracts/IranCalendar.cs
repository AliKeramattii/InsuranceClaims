using System.Globalization;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// The day a person means in a search or a report: a calendar day in Iran, a fixed UTC+03:30 since daylight
/// saving was abolished in 2022. Instants are stored and compared in UTC (ADR-044).
/// </summary>
public static class IranCalendar
{
    private static readonly TimeSpan Offset = new(3, 30, 0);

    /// <summary>Reads yyyy-MM-dd as the instant at which that day starts in Iran, in UTC.</summary>
    public static bool TryReadStartOfDay(string? input, out DateTimeOffset start)
    {
        // The first day of the calendar has no start in UTC.
        if (DateOnly.TryParseExact(input, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day)
            && day > DateOnly.MinValue)
        {
            start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue) - Offset, TimeSpan.Zero);
            return true;
        }

        start = default;
        return false;
    }
}
