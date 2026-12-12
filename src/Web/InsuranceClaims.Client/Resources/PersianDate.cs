using System.Globalization;

namespace InsuranceClaims.Client.Resources;

/// <summary>A moment as the Persian (Jalali) calendar date and time a person in Iran reads, in Persian digits.</summary>
public static class PersianDate
{
    private static readonly PersianCalendar Calendar = new();

    public static string Of(DateTimeOffset moment, TimeSpan offset)
    {
        DateTime local = moment.ToOffset(offset).DateTime;
        string text = string.Create(
            CultureInfo.InvariantCulture,
            $"{Calendar.GetYear(local):0000}/{Calendar.GetMonth(local):00}/{Calendar.GetDayOfMonth(local):00} {local:HH:mm}");
        return PersianDigits.Of(text);
    }
}
