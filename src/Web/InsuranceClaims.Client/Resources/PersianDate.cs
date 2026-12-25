using System.Globalization;

namespace InsuranceClaims.Client.Resources;

/// <summary>A moment as the Persian (Jalali) calendar date and time a person in Iran reads, in Persian digits.</summary>
public static class PersianDate
{
    private static readonly PersianCalendar Calendar = new();

    public static bool TryParse(string text, out DateOnly date)
    {
        date = default;
        string[] fields = PersianDigits.ToAscii(text.Trim()).Split('/');
        if (fields is not [var year, var month, var day]
            || year.Length != 4 || month.Length is < 1 or > 2 || day.Length is < 1 or > 2
            || !int.TryParse(year, NumberStyles.None, CultureInfo.InvariantCulture, out int y)
            || !int.TryParse(month, NumberStyles.None, CultureInfo.InvariantCulture, out int m)
            || !int.TryParse(day, NumberStyles.None, CultureInfo.InvariantCulture, out int d))
        {
            return false;
        }

        try
        {
            date = DateOnly.FromDateTime(Calendar.ToDateTime(y, m, d, 0, 0, 0, 0));
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    public static string Of(DateOnly date)
    {
        DateTime day = date.ToDateTime(TimeOnly.MinValue);
        if (day < Calendar.MinSupportedDateTime)
        {
            return PersianDigits.Of(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) + " (میلادی)";
        }

        return PersianDigits.Of(string.Create(
            CultureInfo.InvariantCulture, $"{Calendar.GetYear(day):0000}/{Calendar.GetMonth(day):00}/{Calendar.GetDayOfMonth(day):00}"));
    }

    private static readonly string[] Months =
        ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];

    /// <summary>In the order of <see cref="DayOfWeek"/>.</summary>
    private static readonly string[] Weekdays = ["یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه", "جمعه", "شنبه"];

    /// <summary>A date as it is said, with its weekday: what a person checks a typed date against.</summary>
    public static string InWords(DateOnly date)
    {
        DateTime day = date.ToDateTime(TimeOnly.MinValue);
        return day < Calendar.MinSupportedDateTime
            ? Of(date)
            : $"{Weekdays[(int)day.DayOfWeek]} {PersianDigits.Of(Calendar.GetDayOfMonth(day))} {Months[Calendar.GetMonth(day) - 1]} {PersianDigits.Of(Calendar.GetYear(day))}";
    }

    public static string Of(DateTimeOffset moment, TimeSpan offset)
    {
        DateTime local = moment.ToOffset(offset).DateTime;
        return $"{Of(DateOnly.FromDateTime(local))} {PersianDigits.Of(local.ToString("HH:mm", CultureInfo.InvariantCulture))}";
    }
}
