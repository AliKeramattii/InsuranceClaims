using InsuranceClaims.Client.Assessments;
using InsuranceClaims.Client.Cases;
using InsuranceClaims.Client.Claims;
using InsuranceClaims.Client.Components;

namespace InsuranceClaims.Client.Resources;

/// <summary>How one status is shown: its words, its colour and its icon. Never the colour alone.</summary>
public sealed record StatusLook(string Label, string Tone, IconName Icon);

/// <summary>
/// The one mapping from the stable status codes of the APIs to what the user sees. The words stay with
/// their area, because the same code reads differently for a case and for an assessment offer; the
/// colour and icon follow the meaning of the code and are the same everywhere.
/// </summary>
public static class StatusCatalog
{
    public static StatusLook Case(string code) => Look(CaseLabels.State(code), code);

    /// <summary>An open offer waits for an assessor; nothing is late or under way yet.</summary>
    public static StatusLook Assessment(string code) =>
        code == "Open" ? new(AssessmentText.State(code), "info", IconName.Clock) : Look(AssessmentText.State(code), code);

    public static StatusLook Claim(string? code) => Look(ClaimText.State(code), code);

    /// <summary>A status whose words the caller already has, such as the answer to a document request.</summary>
    public static StatusLook Look(string label, string? code)
    {
        (string tone, IconName icon) = code switch
        {
            "Draft" or "Revising" => ("info", IconName.Document),
            "Assigned" => ("info", IconName.User),
            "Open" or "Active" or "InProgress" or "UnderReview" or "AwaitingReassessment" or "AwaitingResponse"
                or "Quarantined" or "NotConfirmed" => ("warning", IconName.Clock),
            "AwaitingDocuments" => ("warning", IconName.Document),
            "RequiresCorrection" or "CorrectionRequested" or "CorrectionRequired" or "CorrectableRejection"
                or "Discrepancy" or "SuspectedDuplicate"
                => ("warning", IconName.Alert),
            "DestinationReview" or "Submitted" => ("review", IconName.Send),
            "Accepted" or "Approved" or "Valid" or "Completed" or "Closed" or "Available" or "Ready" => ("success", IconName.Check),
            "Cancelled" or "Rejected" or "FinalRejection" or "Voided" => ("danger", IconName.Close),
            "Duplicate" => ("neutral", IconName.Copy),
            _ => ("neutral", IconName.Info),
        };
        return new(label, tone, icon);
    }
}
