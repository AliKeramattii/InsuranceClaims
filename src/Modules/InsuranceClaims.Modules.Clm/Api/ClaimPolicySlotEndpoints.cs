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
    private static async Task<IResult> SetPolicySlotAsync(Guid caseId, Guid requestId, ClaimPolicySlotInput body,
        HttpContext http, ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant, IAuditTrail audit,
        IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        CasePolicySlot? slot = body.PolicySlot;
        if (slot is not null && !CasePolicySlot.IsKnown(slot.Side, slot.Coverage))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["policySlot"] = ["Select a known party side and coverage, or pass null to clear the selection."],
            });
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        CaseStatus? parent = await cases.LockAsync(caseId, transaction.GetDbTransaction(), cancellationToken);
        ClaimRequest? request = await database.Requests.SingleOrDefaultAsync(
            x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        if (parent is null || request is null)
        {
            return Unavailable();
        }
        if (Precondition(http, request) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open" || !CanEditClaim(request.State))
        {
            return Conflict("claim_not_editable");
        }
        if (slot is not null && !await cases.HasPolicySlotAsync(caseId, slot, cancellationToken))
        {
            return Conflict("policy_slot_unavailable");
        }

        ClaimVersion version = await CurrentVersionAsync(database, caseId, requestId, cancellationToken);
        version.PolicySide = slot?.Side;
        version.PolicyCoverage = slot?.Coverage;
        http.Response.Headers.CacheControl = "no-store";
        return await SaveDraftChangeAsync(transaction, database, request, version, http, Tenant(tenant),
            "ClaimDraft.SetPolicySlot", "ClaimPolicySlotChanged", audit, ledger, clock, cancellationToken);
    }

    private static CasePolicySlot? SelectedPolicySlot(ClaimVersion version) =>
        version.PolicySide is { } side && version.PolicyCoverage is { } coverage ? new(side, coverage) : null;

    private static async Task<string?> PolicySlotBlockerAsync(ICaseDirectory cases, ClaimVersion version,
        CancellationToken cancellationToken)
    {
        if (SelectedPolicySlot(version) is not { } slot)
        {
            return "policy_slot_required";
        }
        return await cases.HasPolicySlotAsync(version.CaseId, slot, cancellationToken) ? null : "policy_slot_unavailable";
    }
}

internal sealed record ClaimPolicySlotInput([property: JsonRequired] CasePolicySlot? PolicySlot);
