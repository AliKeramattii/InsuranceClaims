using System.Data.Common;
using System.Text.Json.Serialization;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class ClaimDraftEndpoints
{
    private static async Task<IResult> GetReferralDestinationAsync(Guid caseId, Guid requestId, HttpContext http,
        ClmDbContext database, ICurrentTenant tenant, IOrganizationRelationshipAuthority relationships,
        CancellationToken cancellationToken)
    {
        CurrentDraft? draft = await ReadDraftAsync(database, caseId, requestId, cancellationToken);
        if (draft is null)
        {
            return Unavailable();
        }

        IReadOnlyList<RelatedInsurer> insurers = await relationships.ListActiveInsurersAsync(
            Tenant(tenant).TenantId, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        SetETag(http, VersionOf(draft.Request));
        return Results.Ok(new ClaimReferralDestination(draft.Version.InsurerOrganizationId, insurers));
    }

    private static async Task<IResult> SetReferralDestinationAsync(Guid caseId, Guid requestId,
        ClaimReferralDestinationInput body, HttpContext http, ClmDbContext database, ICaseDirectory cases,
        ICurrentTenant tenant, IOrganizationRelationshipAuthority relationships, IAuditTrail audit,
        IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (body.InsurerOrganizationId == Guid.Empty)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["insurerOrganizationId"] = ["Must identify an insurer organization, or be null."],
            });
        }

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        DbTransaction shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
        ClaimRequest? request = await database.Requests
            .SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        if (request is null || parent is null)
        {
            return Unavailable();
        }

        if (Precondition(http, request) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open" || request.State != Draft)
        {
            return Conflict("claim_not_editable");
        }

        TenantContext actor = Tenant(tenant);
        if (body.InsurerOrganizationId is { } insurer && await relationships.LockActiveAsync(
                actor.TenantId, insurer, shared, cancellationToken) is null)
        {
            return Conflict("insurer_relationship_unavailable");
        }

        ClaimVersion version = await database.Versions.SingleAsync(x => x.CaseId == caseId && x.RequestId == requestId
            && x.VersionNumber == InitialVersion, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        version.InsurerOrganizationId = body.InsurerOrganizationId;
        return await SaveDraftChangeAsync(transaction, database, request, version, http, actor,
            "ClaimDraft.SetReferralDestination", "ClaimReferralDestinationChanged", audit, ledger,
            clock, cancellationToken);
    }
}

internal sealed record ClaimReferralDestinationInput([property: JsonRequired] Guid? InsurerOrganizationId);
internal sealed record ClaimReferralDestination(Guid? InsurerOrganizationId, IReadOnlyList<RelatedInsurer> AvailableInsurers);
