using System.Globalization;
using InsuranceClaims.Client.Resources;

namespace InsuranceClaims.Client.Cases;

/// <summary>The moment of the accident as it is typed: a Jalali date and a time of day, each in its own field.</summary>
public sealed record AccidentTime(string Date, string Time)
{
    private static readonly string[] IsoFormats = ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.fff"];

    public static readonly AccidentTime Empty = new(string.Empty, string.Empty);

    public bool IsEmpty => string.IsNullOrWhiteSpace(Date) && string.IsNullOrWhiteSpace(Time);

    public bool HasDate => PersianDate.TryParse(Date, out _);

    public bool HasTime => TryReadTime(Time, out _);

    public static AccidentTime Of(DateTimeOffset moment, TimeSpan offset) => Split(PersianDate.Of(moment, offset));

    /// <summary>The date field after typing. A whole moment pasted into it is taken apart, so nothing is typed twice.</summary>
    public AccidentTime WithDate(string typed)
    {
        if (DateTime.TryParseExact(PersianDigits.ToAscii(typed.Trim()), IsoFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out DateTime moment))
        {
            return Of(new DateTimeOffset(moment, TimeSpan.Zero), TimeSpan.Zero);
        }

        AccidentTime parts = Split(typed);
        return parts.HasTime ? parts : this with { Date = typed };
    }

    public bool TryRead(out DateTime local)
    {
        bool read = PersianDate.TryParse(Date, out DateOnly day) & TryReadTime(Time, out TimeOnly time);
        local = read ? day.ToDateTime(time) : default;
        return read;
    }

    public override string ToString() => $"{Date} {Time}".Trim();

    private static AccidentTime Split(string text)
    {
        string trimmed = text.Trim();
        int space = trimmed.LastIndexOf(' ');
        return space < 0 ? new(trimmed, string.Empty) : new(trimmed[..space].TrimEnd(), trimmed[(space + 1)..]);
    }

    private static bool TryReadTime(string text, out TimeOnly time) => TimeOnly.TryParseExact(
        PersianDigits.ToAscii(text.Trim()), "H:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
