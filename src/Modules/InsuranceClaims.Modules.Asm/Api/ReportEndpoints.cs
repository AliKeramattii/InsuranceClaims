using System.Data.Common;
using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Asm.Api;

/// <summary>
/// The report of an assignment and its review by a broker. Submitting ends the assignment; asking for
/// a correction gives the same assignment back (BR-053, BR-054).
/// </summary>
internal static partial class AssessmentEndpoints
{
    internal const long MaximumAmountRials = 1_000_000_000_000_000;
    internal const int MaximumNotes = 4000;
    internal const int MaximumAttachments = 20;

    private const string Draft = "Draft";
    private const string Approved = "Approved";
    private const string CorrectionRequested = "CorrectionRequested";

    private static void MapReport(RouteGroupBuilder report)
    {
        report.MapGet("", GetReportAsync)
            .WithName("GetAssignmentReport")
            .RequirePermission(TenantOperations.WorkOnAssignments);
        report.MapPut("", SaveDraftAsync)
            .WithName("SaveReportDraft")
            .RequirePermission(TenantOperations.WorkOnAssignments);
        report.MapPost("submit", SubmitAsync)
            .WithName("SubmitReport")
            .RequirePermission(TenantOperations.WorkOnAssignments);
        report.MapPost("versions/{v:int}/approve", ApproveAsync)
            .WithName("ApproveReportVersion")
            .RequirePermission(TenantOperations.ReviewReports);
        report.MapPost("request-correction", RequestCorrectionAsync)
            .WithName("RequestReportCorrection")
            .RequirePermission(TenantOperations.ReviewReports);
    }

    private static async Task<IResult> GetReportAsync(
        Guid assignmentId,
        HttpContext http,
        ICaseDirectory cases,
        AsmDbContext database,
        ICurrentTenant tenant,
        CancellationToken cancellationToken)
    {
        Assignment? assignment = await OwnAsync(database, assignmentId, tenant, cancellationToken);
        if (assignment is null || assignment.State != Active
            || await cases.FindAsync(assignment.CaseId, cancellationToken) is not { State: Open, LossKind: "Financial" or "Both" })
        {
            return Unavailable();
        }

        SetETag(http, assignment.RowVersion);
        return Results.Ok(new ReportResponse(
            await ForAssessorAsync(assignment, cases, database, cancellationToken),
            await VersionsAsync(database, assignmentId, cancellationToken)));
    }

    private static async Task<IResult> SaveDraftAsync(
        Guid assignmentId,
        ReportDraftRequest body,
        HttpContext http,
        ICaseDirectory cases,
        IAssessmentFiles files,
        AsmDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        IAssessorEligibility eligibility,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = ValidateDraft(body);
        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        Assignment? assignment = await OwnAsync(database, assignmentId, tenant, cancellationToken);
        if (assignment is null)
        {
            return Unavailable();
        }

        if (await WorkProblemAsync(assignment, http, cases, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        TenantContext actor = Required(tenant);
        Guid[] attachments = [.. (body.AttachmentIds ?? []).Distinct()];
        if (body.DamageItems is { Count: > 0 } items)
        {
            var facts = await cases.FindForAssessmentAsync(assignment.CaseId, cancellationToken);
            if (facts is null || facts.LossKind is not ("Financial" or "Both") || items.Any(x => x.VehiclePosition > facts.VehicleModels.Count))
                return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["damageItems"] = ["Invalid vehicle."] });
        }
        if (!await files.AreAllUploadedByAsync(assignment.CaseId, assignmentId, attachments, actor.AccountId, cancellationToken))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["attachmentIds"] = ["Each must be a file uploaded through this assignment."],
            });
        }

        DateTimeOffset now = clock.GetUtcNow();
        if (assignment.ProgressState == Assignment.Assigned)
        {
            RecordProgress(database, assignment, Assignment.InProgress, null, actor.AccountId, now);
        }

        ReportVersion? latest = await LatestAsync(database, assignmentId, cancellationToken);
        if (latest is null || latest.State != Draft)
        {
            latest = new ReportVersion
            {
                OwnerTenantId = assignment.OwnerTenantId,
                CaseId = assignment.CaseId,
                AssignmentId = assignmentId,
                VersionNumber = (latest?.VersionNumber ?? 0) + 1,
                State = Draft,
                CreatedAt = now,
            };
            database.ReportVersions.Add(latest);
        }

        // An older client must not silently erase associations or orphan their attachments.
        if (body.DamageItems is null && latest.DamageItemsJson is not null)
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["damageItems"] = ["Include the existing items."] });
        latest.DamageItemsJson = body.DamageItems is { Count: > 0 }
            ? System.Text.Json.JsonSerializer.Serialize(body.DamageItems) : null;
        latest.EstimatedFinancialAmountRials = body.EstimatedFinancialAmountRials;
        latest.Notes = body.Notes?.Trim();
        List<ReportAttachment> stored = await database.ReportAttachments
            .Where(x => x.AssignmentId == assignmentId && x.VersionNumber == latest.VersionNumber)
            .ToListAsync(cancellationToken);
        database.ReportAttachments.RemoveRange(stored.Where(x => !attachments.Contains(x.DocumentId)));
        database.ReportAttachments.AddRange(attachments.Except(stored.Select(x => x.DocumentId))
            .Select(documentId => new ReportAttachment
            {
                OwnerTenantId = assignment.OwnerTenantId,
                CaseId = assignment.CaseId,
                AssignmentId = assignmentId,
                VersionNumber = latest.VersionNumber,
                DocumentId = documentId,
            }));

        return await CommitReportAsync(
            assignment, "Report.SaveDraft", "Report.DraftSaved", http, cases, database, actor, ledger, audit, now,
            forAssessor: true, cancellationToken, eligibility);
    }

    private static async Task<IResult> SubmitAsync(
        Guid assignmentId,
        HttpContext http,
        ICaseDirectory cases,
        IAssessmentFiles files,
        AsmDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        IAssessorEligibility eligibility,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        Assignment? assignment = await OwnAsync(database, assignmentId, tenant, cancellationToken);
        if (assignment is null)
        {
            return Unavailable();
        }

        if (await WorkProblemAsync(assignment, http, cases, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (assignment.ProgressState == Assignment.AwaitingDocuments)
        {
            return Conflict("assessment_waiting_for_documents");
        }

        ReportVersion? latest = await LatestAsync(database, assignmentId, cancellationToken);
        if (latest is null || latest.State != Draft)
        {
            return Conflict("report_not_draft");
        }

        if (latest.EstimatedFinancialAmountRials is null)
        {
            return Conflict("report_incomplete");
        }

        TenantContext actor = Required(tenant);
        DateTimeOffset now = clock.GetUtcNow();
        latest.State = Submitted;
        latest.SubmittedAt = now;
        latest.SubmittedByAccountId = actor.AccountId;
        assignment.State = Submitted;

        return await CommitReportAsync(
            assignment, "Report.Submit", "Report.Submitted", http, cases, database, actor, ledger, audit, now,
            forAssessor: true, cancellationToken, eligibility,
            shared => CheckEvidenceAsync(database, files, assignment, latest.VersionNumber, shared, pin: true, cancellationToken));
    }

    private static async Task<IResult> ApproveAsync(
        Guid assignmentId,
        int v,
        HttpContext http,
        ICaseDirectory cases,
        IAssessmentFiles files,
        AsmDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        Assignment? assignment = await database.Assignments
            .SingleOrDefaultAsync(x => x.AssignmentId == assignmentId, cancellationToken);
        if (assignment is null)
        {
            return Unavailable();
        }

        ReportVersion? version = await database.ReportVersions
            .SingleOrDefaultAsync(x => x.AssignmentId == assignmentId && x.VersionNumber == v, cancellationToken);
        if (version is null)
        {
            return Unavailable();
        }

        if (Precondition(http, assignment.RowVersion) is { } refusal)
        {
            return refusal;
        }

        if (assignment.State != Submitted || version.State != Submitted)
        {
            return Conflict("report_version_not_submitted");
        }

        TenantContext actor = Required(tenant);
        DateTimeOffset now = clock.GetUtcNow();
        version.State = Approved;
        version.ReviewedAt = now;
        version.ReviewedByAccountId = actor.AccountId;
        assignment.State = Completed;

        return await CommitReportAsync(
            assignment, "Report.Approve", "Report.Approved", http, cases, database, actor, ledger, audit, now,
            forAssessor: false, cancellationToken,
            checkEvidence: shared => CheckEvidenceAsync(database, files, assignment, v, shared, pin: false, cancellationToken));
    }

    private static async Task<IResult> RequestCorrectionAsync(
        Guid assignmentId,
        ReasonRequest body,
        HttpContext http,
        ICaseDirectory cases,
        AsmDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        IAssessorEligibility eligibility,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (ReasonProblem(body) is { } invalid)
        {
            return invalid;
        }

        Assignment? assignment = await database.Assignments
            .SingleOrDefaultAsync(x => x.AssignmentId == assignmentId, cancellationToken);
        if (assignment is null)
        {
            return Unavailable();
        }

        if (Precondition(http, assignment.RowVersion) is { } refusal)
        {
            return refusal;
        }

        ReportVersion? latest = await LatestAsync(database, assignmentId, cancellationToken);
        if (assignment.State != Submitted || latest is null || latest.State != Submitted)
        {
            return Conflict("report_version_not_submitted");
        }

        TenantContext actor = Required(tenant);
        DateTimeOffset now = clock.GetUtcNow();
        latest.State = CorrectionRequested;
        latest.ReviewedAt = now;
        latest.ReviewedByAccountId = actor.AccountId;
        latest.CorrectionReason = body.Reason!.Trim();
        assignment.State = Active;

        return await CommitReportAsync(
            assignment, "Report.RequestCorrection", "Report.CorrectionRequested", http, cases, database, actor,
            ledger, audit, now, forAssessor: false, cancellationToken, eligibility);
    }

    /// <summary>
    /// The report change, the assignment version, the audit record and the event are one transaction.
    /// A concurrent change of the assignment is a 412.
    /// </summary>
    private static async Task<IResult> CommitReportAsync(
        Assignment assignment,
        string action,
        string eventType,
        HttpContext http,
        ICaseDirectory cases,
        AsmDbContext database,
        TenantContext actor,
        IOperationLedger ledger,
        IAuditTrail audit,
        DateTimeOffset now,
        bool forAssessor,
        CancellationToken cancellationToken,
        IAssessorEligibility? assessorEligibility = null,
        Func<DbTransaction, Task<ApiProblem?>>? checkEvidence = null)
    {
        assignment.UpdatedAt = now;
        database.Entry(assignment).Property(x => x.UpdatedAt).IsModified = true;
        await using (IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken))
        {
            var shared = transaction.GetDbTransaction();
            if (await cases.LockAsync(assignment.CaseId, shared, cancellationToken) is not { State: Open } parent)
            {
                return Conflict("case_not_open");
            }
            if (parent.LossKind is not ("Financial" or "Both"))
            {
                return Conflict("bodily_assessment_unavailable");
            }

            if (assessorEligibility is not null && !await assessorEligibility.HasEligibleAssessorAsync(
                    actor.TenantId, assignment.AcceptedByAccountId, shared, cancellationToken))
            {
                return Conflict("assessor_ineligible");
            }

            if (checkEvidence is not null && await checkEvidence(shared) is { } evidenceRefusal)
            {
                return evidenceRefusal;
            }

            try
            {
                await database.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Stale();
            }
            catch (DbUpdateException) when (assignment.State == Active)
            {
                return Conflict("assignment_active");
            }

            await RecordAsync(
                shared, actor, action, eventType, AssignmentKind, assignment.AssignmentId,
                assignment.RowVersion, audit, ledger, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        SetETag(http, assignment.RowVersion);
        return Results.Ok(new ReportResponse(
            forAssessor
                ? await ForAssessorAsync(assignment, cases, database, cancellationToken)
                : ToResponse(assignment),
            await VersionsAsync(database, assignment.AssignmentId, cancellationToken, includeActors: !forAssessor)));
    }

    private static async Task<ApiProblem?> CheckEvidenceAsync(AsmDbContext database, IAssessmentFiles files,
        Assignment assignment, int versionNumber, DbTransaction transaction, bool pin, CancellationToken cancellationToken)
    {
        List<ReportAttachment> attachments = await database.ReportAttachments
            .Where(x => x.CaseId == assignment.CaseId && x.AssignmentId == assignment.AssignmentId
                && x.VersionNumber == versionNumber).ToListAsync(cancellationToken);
        if (attachments.Count == 0)
        {
            return null;
        }

        var versions = await files.ResolveAvailableVersionsAsync(assignment.CaseId, assignment.AssignmentId,
            assignment.AcceptedByAccountId, [.. attachments.Select(x => x.DocumentId)], transaction, cancellationToken);
        if (versions.Count != attachments.Count || (!pin && attachments.Any(x => x.DocumentVersionId != versions[x.DocumentId])))
        {
            return Conflict("attachment_not_available");
        }
        if (pin)
        {
            foreach (ReportAttachment attachment in attachments)
            {
                attachment.DocumentVersionId = versions[attachment.DocumentId];
            }
        }
        return null;
    }

    /// <summary>The assignment only if the caller is its assessor; another's is as missing as none.</summary>
    private static Task<Assignment?> OwnAsync(
        AsmDbContext database, Guid assignmentId, ICurrentTenant tenant, CancellationToken cancellationToken)
    {
        Guid accountId = Required(tenant).AccountId;
        return database.Assignments.SingleOrDefaultAsync(
            x => x.AssignmentId == assignmentId && x.AcceptedByAccountId == accountId, cancellationToken);
    }

    private static async Task<ApiProblem?> WorkProblemAsync(
        Assignment assignment, HttpContext http, ICaseDirectory cases, CancellationToken cancellationToken)
    {
        if (Precondition(http, assignment.RowVersion) is { } refusal)
        {
            return refusal;
        }

        if (assignment.State != Active)
        {
            return Conflict("assignment_not_active");
        }

        return (await cases.FindAsync(assignment.CaseId, cancellationToken))?.State == "Open"
            ? null
            : Conflict("case_not_open");
    }

    private static Task<ReportVersion?> LatestAsync(
        AsmDbContext database, Guid assignmentId, CancellationToken cancellationToken) =>
        database.ReportVersions
            .Where(x => x.AssignmentId == assignmentId)
            .OrderByDescending(x => x.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken);

    private static async Task<IReadOnlyList<ReportVersionResponse>> VersionsAsync(
        AsmDbContext database, Guid assignmentId, CancellationToken cancellationToken, bool includeActors = false)
    {
        List<ReportVersion> versions = await database.ReportVersions.AsNoTracking()
            .Where(x => x.AssignmentId == assignmentId)
            .OrderBy(x => x.VersionNumber)
            .ToListAsync(cancellationToken);
        ILookup<int, ReportAttachment> attachments = (await database.ReportAttachments.AsNoTracking()
            .Where(x => x.AssignmentId == assignmentId)
            .OrderBy(x => x.DocumentId)
            .ToListAsync(cancellationToken))
            .ToLookup(x => x.VersionNumber);

        return
        [
            .. versions.Select(x => new ReportVersionResponse(
                x.VersionNumber, x.State, x.EstimatedFinancialAmountRials, x.Notes,
                [.. attachments[x.VersionNumber].Select(a => a.DocumentId).Order()], x.CreatedAt, x.SubmittedAt, x.ReviewedAt,
                x.CorrectionReason, includeActors ? x.SubmittedByAccountId : null, includeActors ? x.ReviewedByAccountId : null,
                [.. attachments[x.VersionNumber].Where(a => a.DocumentVersionId.HasValue)
                    .Select(a => new ReportAttachmentVersion(a.DocumentId, a.DocumentVersionId!.Value))],
                x.DamageItemsJson is null ? [] : System.Text.Json.JsonSerializer.Deserialize<VehicleDamageItem[]>(x.DamageItemsJson)!)),
        ];
    }

    internal static Dictionary<string, string[]> ValidateDraft(ReportDraftRequest body)
    {
        Dictionary<string, string[]> errors = [];
        if (body.EstimatedFinancialAmountRials is < 0 or > MaximumAmountRials)
        {
            errors["estimatedFinancialAmountRials"] = [$"0 to {MaximumAmountRials}."];
        }

        if (body.Notes is not null && !IsText(body.Notes, MaximumNotes))
        {
            errors["notes"] = [$"1 to {MaximumNotes} characters when present."];
        }

        if (body.DamageItems is { } items && (items.Count > MaximumNotes ||
            items.Any(x => x is null || x.VehiclePosition is < 1 or > 2 || string.IsNullOrWhiteSpace(x.Description)
                || !IsText(x.Description, MaximumNotes) || x.AttachmentIds is null || x.AttachmentIds.Count > MaximumAttachments
                || x.AttachmentIds.Distinct().Count() != x.AttachmentIds.Count
                || x.AttachmentIds.Any(id => id == Guid.Empty || body.AttachmentIds?.Contains(id) != true))
            || items.Sum(x => x.Description.Length) > MaximumNotes))
        {
            errors["damageItems"] = ["Use existing vehicles, up to 4000 description characters and distinct report attachments."];
        }
        if (body.AttachmentIds is { Count: > MaximumAttachments })
        {
            errors["attachmentIds"] = [$"At most {MaximumAttachments}."];
        }

        return errors;
    }
}
