using System.Data.Common;
using System.Security.Claims;
using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Host.Messaging;

internal sealed class StaffNoticePolicy(string eventType, IServiceProvider services) : IInAppNotificationPolicy
{
    public string EventType => eventType;

    private IEnumerable<(bool Office, TenantOperation[] Rights)> Audiences()
    {
        if (EventType == "Case.Registered") yield return (true, [TenantOperations.ReadCase]);
        if (EventType == "ClaimResponseRecorded") yield return (true, [TenantOperations.ReadClaimDrafts]);
        if (EventType is "ExternalPaymentRecorded" or "ExternalPaymentCorrected" or "ExternalPaymentVoided"
            or "ExternalPaymentHeld" or "ExternalPaymentReported") yield return (true, [TenantOperations.ReadClaimFinancials]);
        if (EventType == "AssessmentOffer.Created")
            yield return (false, [TenantOperations.RespondToAssessmentOffers, TenantOperations.WorkOnAssignments]);
        if (EventType is "Assignment.Created" or "Report.CorrectionRequested")
            yield return (false, [TenantOperations.WorkOnAssignments]);
        if (EventType == "Assignment.Created") yield return (true, [TenantOperations.ReadAssessment]);
        if (EventType == "Report.Submitted")
            yield return (true, [TenantOperations.ReadAssessment, TenantOperations.ReviewReports]);
    }

    private string Kind => EventType switch
    {
        "Case.Registered" => "Case",
        "AssessmentOffer.Created" => "AssessmentOffer",
        "Assignment.Created" or "Report.Submitted" or "Report.CorrectionRequested" => "Assignment",
        _ => "ClaimRequest",
    };

    private Task<Guid[]> VisibleAsync(TenantContext staff, bool office, Guid? id, DbTransaction? tx, CancellationToken token) =>
        Kind switch
        {
            "Case" => services.GetRequiredService<ICaseAudience>().EligibleCasesAsync(staff.TenantId, staff.AccountId,
                id is Guid target ? [target] : null, tx, token),
            "ClaimRequest" => services.GetRequiredService<IClaimAudience>().RequestsAsync(staff.TenantId, id, tx, token),
            _ => services.GetRequiredService<IAssessmentNotices>().VisibleAsync(EventType, staff.TenantId,
                staff.AccountId, office, id, tx, token),
        };

    public async Task<IReadOnlyCollection<InAppNotificationRecipient>> ResolveRecipientsAsync(
        InAppNotificationEvent message, DbTransaction transaction, CancellationToken token)
    {
        if (message.SourceKind != Kind) return [];
        var audience = services.GetRequiredService<INotificationAudience>();
        HashSet<InAppNotificationRecipient> result = [];
        foreach (var (office, rights) in Audiences())
        {
            foreach (var staff in await audience.StaffAsync(message.TenantId, rights, transaction, token))
            {
                var visible = await VisibleAsync(staff, office, message.SourceId, transaction, token);
                if (visible.Length != 0) result.Add(new(staff.TenantId, staff.AccountId, staff.MembershipId));
            }
        }
        return result;
    }

    public async Task<Guid[]> VisibleSourceIdsAsync(InAppNotificationRecipient recipient, CancellationToken token)
    {
        if (recipient.MembershipId is null || services.GetRequiredService<ICurrentTenant>().Context is not { } current
            || current.TenantId != recipient.TenantId || current.AccountId != recipient.AccountId
            || current.MembershipId != recipient.MembershipId) return [];
        var user = services.GetRequiredService<IHttpContextAccessor>().HttpContext?.User;
        bool mfa = user?.FindFirstValue(SessionClaimTypes.AuthLevel) == AuthLevels.Mfa;
        HashSet<Guid> ids = [];
        foreach (var (office, rights) in Audiences())
        {
            if (await services.GetRequiredService<INotificationAudience>().CanReadAsync(current, rights, mfa, token))
                ids.UnionWith(await VisibleAsync(current, office, null, null, token));
        }
        return ids.ToArray();
    }
}
