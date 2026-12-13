using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InsuranceClaims.Modules.Doc.Api;

/// <summary>
/// The files an assessor adds to the case of an active assignment, under the rules of the case
/// attachments. An assessor lists and downloads only their own uploads, and nothing once the
/// assignment ends (BR-050). Contract: wwwroot/openapi/assessments.json in the host.
/// </summary>
internal static partial class AttachmentEndpoints
{
    internal static void MapForAssessor(RouteGroupBuilder attachments)
    {
        attachments.MapGet("", ListOwnAsync)
            .WithName("ListAssignmentAttachments")
            .RequirePermission(TenantOperations.WorkOnAssignments);
        attachments.MapPost("", UploadOwnAsync)
            .WithName("UploadAssignmentAttachment")
            .RequirePermission(TenantOperations.WorkOnAssignments);
        attachments.MapGet("{attachmentId:guid}/content", DownloadOwnAsync)
            .WithName("DownloadAssignmentAttachment")
            .RequirePermission(TenantOperations.WorkOnAssignments);
    }

    private static async Task<IResult> ListOwnAsync(
        Guid assignmentId,
        IAssignmentAccess assignments,
        ICurrentTenant tenant,
        DocDbContext database,
        CancellationToken cancellationToken)
    {
        Guid accountId = Required(tenant).AccountId;
        return await assignments.FindActiveCaseAsync(assignmentId, accountId, cancellationToken) is { } caseId
            ? Results.Ok(await AttachmentsAsync(database, caseId, accountId, cancellationToken))
            : Unavailable();
    }

    private static async Task<IResult> UploadOwnAsync(
        Guid assignmentId,
        HttpContext http,
        IAssignmentAccess assignments,
        ICaseDirectory cases,
        DocDbContext database,
        ICurrentTenant tenant,
        IPrivateFileStore store,
        IFileScanner scanner,
        IAuditTrail audit,
        TimeProvider clock,
        ILoggerFactory loggers,
        CancellationToken cancellationToken) =>
        await assignments.FindActiveCaseAsync(assignmentId, Required(tenant).AccountId, cancellationToken)
            is { } caseId
            ? await StoreAsync(
                caseId, $"/api/assignments/{assignmentId}/attachments", http, cases, database, tenant, store,
                scanner, audit, clock, loggers, cancellationToken)
            : Unavailable();

    private static async Task<IResult> DownloadOwnAsync(
        Guid assignmentId,
        Guid attachmentId,
        HttpContext http,
        IAssignmentAccess assignments,
        IAssessmentFiles files,
        DocDbContext database,
        ICurrentTenant tenant,
        IPrivateFileStore store,
        IDisclosureAudit disclosures,
        IHostEnvironment environment,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        Guid accountId = Required(tenant).AccountId;
        if (await assignments.FindActiveCaseAsync(assignmentId, accountId, cancellationToken) is not { } caseId
            || !await files.AreAllUploadedByAsync(caseId, [attachmentId], accountId, cancellationToken))
        {
            return Unavailable();
        }

        return await DownloadAsync(
            caseId, attachmentId, http, database, tenant, store, disclosures, environment, loggers,
            cancellationToken);
    }
}
