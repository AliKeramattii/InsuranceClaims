using System.Data.Common;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Host.Messaging;

internal sealed class PersonalNoticePolicy(string eventType, IServiceProvider services) : IInAppNotificationPolicy
{
    public string EventType => eventType;
    private bool Review => EventType == "DocumentResponse.Reviewed";
    private bool Documents => EventType == "DocumentRequest.Created";

    public async Task<IReadOnlyCollection<InAppNotificationRecipient>> ResolveRecipientsAsync(
        InAppNotificationEvent message, DbTransaction transaction, CancellationToken token)
    {
        if (message.SourceKind != (Review ? "DocumentResponse" : Documents ? "DocumentRequest" : "Case")
            || !await services.GetRequiredService<IBrokerageActivity>().LockActiveAsync(message.TenantId, transaction, token))
            return [];
        var grants = await services.GetRequiredService<ICaseAudience>().CurrentAsync(message.TenantId, EventType,
            null, transaction, token);
        var candidates = Review
            ? Reviewed(grants, await services.GetRequiredService<IRequestAudience>().ReviewedAsync(
                message.TenantId, message.SourceId, null, transaction, token)).Select(x => x.AccountId)
            : Documents
            ? Addressed(grants, await services.GetRequiredService<IRequestAudience>().OpenAsync(
                message.TenantId, message.SourceId, transaction, token)).Select(x => x.Account)
            : grants.Where(x => x.CaseId == message.SourceId).Select(x => x.AccountId);
        var active = await services.GetRequiredService<IPersonalAudience>().ActiveAsync(
            candidates.Distinct().ToArray(), transaction, token);
        var recipients = active.Select(id => new InAppNotificationRecipient(message.TenantId, id, null)).ToList();
        if (EventType == "Case.Registered")
            recipients.AddRange(await new StaffNoticePolicy(EventType, services).ResolveRecipientsAsync(message, transaction, token));
        return recipients;
    }

    public async Task<Guid[]> VisibleSourceIdsAsync(InAppNotificationRecipient recipient, CancellationToken token)
    {
        if (recipient.MembershipId != null && EventType == "Case.Registered")
            return await new StaffNoticePolicy(EventType, services).VisibleSourceIdsAsync(recipient, token);
        if (recipient.MembershipId != null || !await services.GetRequiredService<IBrokerageActivity>()
            .IsActiveAsync(recipient.TenantId, token)) return [];
        var grants = await services.GetRequiredService<ICaseAudience>().CurrentAsync(recipient.TenantId, EventType,
            recipient.AccountId, null, token);
        if (Review)
            return Reviewed(grants, await services.GetRequiredService<IRequestAudience>().ReviewedAsync(
                recipient.TenantId, null, recipient.AccountId, null, token)).Select(x => x.VersionId).Distinct().ToArray();
        if (!Documents) return grants.Select(x => x.CaseId).Distinct().ToArray();
        var requests = await services.GetRequiredService<IRequestAudience>().OpenAsync(recipient.TenantId, null, null, token);
        return Addressed(grants, requests).Select(x => x.Request).Distinct().ToArray();
    }

    internal static IEnumerable<ReviewedResponse> Reviewed(AudienceGrant[] grants, ReviewedResponse[] responses) =>
        from grant in grants
        join row in responses on new { grant.CaseId, grant.PartyId, grant.AccountId, grant.GrantId }
            equals new { row.CaseId, row.PartyId, row.AccountId, row.GrantId }
        select row;

    internal static IEnumerable<(Guid Account, Guid Request)> Addressed(AudienceGrant[] grants, AddressedItem[] items) =>
        from grant in grants
        join item in items on new { grant.CaseId, grant.PartyId } equals new { item.CaseId, item.PartyId }
        select (grant.AccountId, item.RequestId);
}
