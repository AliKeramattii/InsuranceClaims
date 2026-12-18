using InsuranceClaims.Client.Resources;

namespace InsuranceClaims.Client.Cases;

/// <summary>The words for the stable codes of the cases API.</summary>
public static class CaseLabels
{
    public const string DraftState = "Draft";

    public static string Tone(string state) => state switch
    {
        "Open" or "DestinationReview" => "warning",
        "Closed" => "success",
        "Duplicate" or "Cancelled" => "danger",
        _ => "neutral",
    };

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
