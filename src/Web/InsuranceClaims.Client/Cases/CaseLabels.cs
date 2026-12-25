using InsuranceClaims.Client.Resources;

namespace InsuranceClaims.Client.Cases;

/// <summary>The words for the stable codes of the cases API.</summary>
public static class CaseLabels
{
    public const string DraftState = "Draft";

    /// <summary>Every case state, in the order a case usually passes through them.</summary>
    public static readonly string[] States = [DraftState, "Open", "DestinationReview", "Duplicate", "Cancelled", "Closed"];

    public static string Accident(string? code) => code switch
    {
        "TwoVehicle" => UiText.AccidentTwoVehicle,
        "SingleVehicle" => UiText.AccidentSingleVehicle,
        "Pedestrian" => UiText.AccidentPedestrian,
        "FixedObject" => UiText.AccidentFixedObject,
        "ThirdPartyProperty" => UiText.AccidentThirdPartyProperty,
        _ => code ?? UiText.ValueUnset,
    };

    public static string Loss(string? code) => code switch
    {
        "Financial" => UiText.LossFinancial,
        "Bodily" => UiText.LossBodily,
        "Both" => UiText.LossBoth,
        _ => UiText.LossUnset,
    };

    /// <summary>A vehicle by its place in the case, counted from zero.</summary>
    public static string Vehicle(int index) => index switch
    {
        0 => "خودروی اول",
        1 => "خودروی دوم",
        _ => $"خودروی {PersianDigits.Of(index + 1)}",
    };

    /// <summary>Coordinates as every map writes them, whatever the culture of the page.</summary>
    public static string Point(AccidentPoint point) => FormattableString.Invariant($"{point.Latitude:0.######}, {point.Longitude:0.######}");

    public static string State(string code) => code switch
    {
        DraftState => UiText.StateDraft,
        "Open" => UiText.StateOpen,
        "DestinationReview" => UiText.StateDestinationReview,
        "Duplicate" => UiText.StateDuplicate,
        "Cancelled" => UiText.StateCancelled,
        "Closed" => UiText.StateClosed,
        _ => UiText.StateOther,
    };
}
