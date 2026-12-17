using System.Data;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class ClaimDraftEndpoints
{
    private static async Task<IResult> ListPaymentDiscrepanciesAsync(Guid caseId, Guid requestId, Guid paymentId, int? offset,
        HttpContext http, ClmDbContext database, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken token)
    {
        int skip = offset ?? 0;
        if (skip < 0 || skip > int.MaxValue - ListLimit)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["offset"] = ["Invalid offset."] });
        }

        var claim = await database.Requests.AsNoTracking().SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, token);
        if (claim is null || !await database.Payments.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId
            && x.PaymentId == paymentId, token))
        {
            return Unavailable();
        }

        var page = await (
            from report in database.PaymentDiscrepancies.AsNoTracking()
            where report.CaseId == caseId && report.RequestId == requestId && report.PaymentId == paymentId
            join resolution in database.DiscrepancyResolutions.AsNoTracking()
                on new { report.OwnerTenantId, report.CaseId, report.RequestId, report.PaymentId, report.DiscrepancyId }
                equals new { resolution.OwnerTenantId, resolution.CaseId, resolution.RequestId, resolution.PaymentId, resolution.DiscrepancyId }
                into decisions
            from decision in decisions.DefaultIfEmpty()
            join investigation in database.DiscrepancyInvestigations.AsNoTracking()
                on new { report.OwnerTenantId, report.CaseId, report.RequestId, report.PaymentId, report.DiscrepancyId }
                equals new { investigation.OwnerTenantId, investigation.CaseId, investigation.RequestId, investigation.PaymentId, investigation.DiscrepancyId }
                into investigations
            from investigation in investigations.DefaultIfEmpty()
            orderby report.ReportedAt descending, report.DiscrepancyId
            select new
            {
                report.DiscrepancyId, report.PaymentVersionNumber, report.ReportedAt, report.Reason,
                State = decision == null ? "Open" : "ResolvedWithoutAdjustment",
                ResolvedAt = (DateTimeOffset?)decision!.ResolvedAt,
                ResolutionReason = decision!.Reason,
                ResolutionEvidenceDocumentId = (Guid?)decision!.EvidenceDocumentId,
                ResolutionEvidenceVersionId = (Guid?)decision!.EvidenceVersionId,
                ResolvedByAccountId = (Guid?)decision!.ResolvedByAccountId,
                InvestigationStartedAt = (DateTimeOffset?)investigation!.StartedAt,
                InvestigationStartedByAccountId = (Guid?)investigation!.StartedByAccountId,
                InvestigationReason = investigation!.Reason,
            }).Skip(skip).Take(ListLimit + 1).ToListAsync(token);

        await AuditFinancialReadAsync(audit, Tenant(tenant), requestId, token);
        http.Response.Headers.CacheControl = "no-store";
        SetETag(http, VersionOf(claim));
        return Results.Ok(new { items = page.Take(ListLimit), nextOffset = page.Count > ListLimit ? (int?)(skip + ListLimit) : null });
    }

    private static async Task<IResult> StartDiscrepancyInvestigationAsync(Guid caseId, Guid requestId, Guid paymentId,
        Guid discrepancyId, StartDiscrepancyInvestigationInput body, HttpContext http, ClmDbContext database,
        ICaseDirectory cases, ICurrentTenant tenant, IAuditTrail audit, IOperationLedger ledger, TimeProvider clock,
        CancellationToken token)
    {
        string? reason = body.Reason?.Trim();
        if (reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["reason"] = ["Required, maximum 500 characters."] });
        }

        await using var transaction = await database.Database.BeginTransactionAsync(token);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, token);
        var claim = await database.Requests.SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, token);
        var report = await database.PaymentDiscrepancies.AsNoTracking().SingleOrDefaultAsync(x =>
            x.CaseId == caseId && x.RequestId == requestId && x.PaymentId == paymentId && x.DiscrepancyId == discrepancyId, token);
        if (parent is null || claim is null || report is null)
        {
            return Unavailable();
        }
        if (Precondition(http, claim) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open")
        {
            return Conflict("case_not_open");
        }
        if (!await database.OpenDiscrepancies(caseId).AnyAsync(x => x.RequestId == requestId && x.PaymentId == paymentId
            && x.DiscrepancyId == discrepancyId, token))
        {
            return Conflict("discrepancy_already_resolved");
        }
        if (await database.DiscrepancyInvestigations.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId
            && x.PaymentId == paymentId && x.DiscrepancyId == discrepancyId, token))
        {
            return Conflict("discrepancy_investigation_already_started");
        }

        TenantContext actor = Tenant(tenant);
        ClaimPaymentDiscrepancyInvestigation investigation = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, PaymentId = paymentId,
            DiscrepancyId = discrepancyId, Reason = reason, StartedAt = clock.GetUtcNow(), StartedByAccountId = actor.AccountId,
        };
        database.DiscrepancyInvestigations.Add(investigation);
        claim.UpdatedAt = investigation.StartedAt;
        database.Entry(claim).Property(x => x.UpdatedAt).IsModified = true;
        try
        {
            await database.SaveChangesAsync(token);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }

        await RecordAsync(shared, claim, actor, "PaymentDiscrepancy.StartInvestigation",
            "PaymentDiscrepancyInvestigationStarted", audit, ledger, token);
        await transaction.CommitAsync(token);
        http.Response.Headers.CacheControl = "no-store";
        SetETag(http, VersionOf(claim));
        return Results.Ok(new { discrepancyId, report.PaymentVersionNumber, investigation.StartedAt,
            investigation.StartedByAccountId, investigation.Reason });
    }

    private static async Task<IResult> ResolvePaymentDiscrepancyAsync(Guid caseId, Guid requestId, Guid paymentId, Guid discrepancyId,
        ResolvePaymentDiscrepancyInput body, HttpContext http, ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant,
        ICaseDocumentVersions documents, IAuditTrail audit, IOperationLedger ledger, TimeProvider clock, CancellationToken token)
    {
        string? reason = body.Reason?.Trim();
        if (reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl)
            || body.EvidenceDocumentId == Guid.Empty || body.EvidenceVersionId == Guid.Empty)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["resolution"] = ["A reason and the exact evidence document version are required."],
            });
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, token);
        TenantContext actor = Tenant(tenant);
        var claim = await database.Requests.SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, token);
        var report = await database.PaymentDiscrepancies.SingleOrDefaultAsync(x =>
            x.CaseId == caseId && x.RequestId == requestId && x.PaymentId == paymentId && x.DiscrepancyId == discrepancyId, token);
        if (parent is null || claim is null || report is null)
        {
            return Unavailable();
        }
        bool recordingOrganization = await database.Payments.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId
            && x.PaymentId == paymentId && x.RecordingOrganizationId == actor.OrganizationId, token);
        if (!recordingOrganization)
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "payment_recording_organization_required");
        }
        if (Precondition(http, claim) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open")
        {
            return Conflict("case_not_open");
        }
        if (!await database.OpenDiscrepancies(caseId).AnyAsync(x => x.RequestId == requestId && x.PaymentId == paymentId
            && x.DiscrepancyId == discrepancyId, token))
        {
            return Conflict("discrepancy_already_resolved");
        }
        if (!await CurrentPaymentVersions(database, caseId, requestId)
            .AnyAsync(x => x.PaymentId == paymentId && x.VersionNumber == report.PaymentVersionNumber, token))
        {
            return Conflict("payment_version_changed");
        }

        string operation = TenantOperations.ResolvePaymentDiscrepancies.Code;
        if (http.RequestServices.GetService<IFreshMfaEvidence>() is not { } mfa
            || !await mfa.IsValidAsync(http, operation, token))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }
        if (http.RequestServices.GetService<IPaymentDiscrepancyEvidence>() is not { } evidence
            || !await documents.IsAvailableAsync(caseId, body.EvidenceDocumentId, body.EvidenceVersionId, token)
            || !await evidence.IsVerifiedAsync(actor, caseId, requestId, paymentId, discrepancyId, report.PaymentVersionNumber,
                body.EvidenceDocumentId, body.EvidenceVersionId, shared, token))
        {
            return Conflict("discrepancy_resolution_evidence_unavailable");
        }

        ClaimPaymentDiscrepancyResolution result = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, PaymentId = paymentId,
            DiscrepancyId = discrepancyId, Reason = reason, EvidenceDocumentId = body.EvidenceDocumentId,
            EvidenceVersionId = body.EvidenceVersionId, ResolvedAt = clock.GetUtcNow(), ResolvedByAccountId = actor.AccountId,
        };
        database.DiscrepancyResolutions.Add(result);
        claim.UpdatedAt = result.ResolvedAt;
        database.Entry(claim).Property(x => x.UpdatedAt).IsModified = true;
        try
        {
            await database.SaveChangesAsync(token);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }

        await RecordAsync(shared, claim, actor, operation, "PaymentDiscrepancyResolvedWithoutAdjustment", audit, ledger, token);
        await transaction.CommitAsync(token);
        http.Response.Headers.CacheControl = "no-store";
        SetETag(http, VersionOf(claim));
        return Results.Ok(new { discrepancyId, state = "ResolvedWithoutAdjustment", result.ResolvedAt });
    }
}

internal sealed record ResolvePaymentDiscrepancyInput(string? Reason, Guid EvidenceDocumentId, Guid EvidenceVersionId);
internal sealed record StartDiscrepancyInvestigationInput(string? Reason);
