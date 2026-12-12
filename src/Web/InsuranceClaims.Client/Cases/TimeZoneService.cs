namespace InsuranceClaims.Client.Cases;

/// <summary>
/// The offset in which times are shown and typed: Iran Standard Time, a fixed UTC+03:30 since daylight
/// saving was abolished in 2022. The API stores and returns UTC.
/// </summary>
public sealed class TimeZoneService
{
    public TimeSpan Offset { get; } = new(3, 30, 0);
}
