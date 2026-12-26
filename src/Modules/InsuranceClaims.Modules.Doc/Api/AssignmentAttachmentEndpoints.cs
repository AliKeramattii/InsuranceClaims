using System.Data.Common;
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
/// attachments. An assessor lists and downloads their own uploads for this assignment while it is
/// active (BR-050). Contract: wwwroot/openapi/assessments.json in the host.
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
        int? offset,
        int? limit,
        IAssignmentAccess assignments,
        ICurrentTenant tenant,
        DocDbContext database,
        CancellationToken cancellationToken)
    {
        if (PageProblem(offset, limit) is { } invalid)
        {
            return invalid;
        }

        AssignmentFileScope scope = new(assignmentId, Required(tenant).AccountId, assignments);
        if (await scope.ActiveCaseAsync(cancellationToken) is not { } caseId)
        {
            return Unavailable();
        }
        var files = await AttachmentsAsync(database, caseId, offset, limit, cancellationToken, scope);
        return await scope.ActiveCaseAsync(cancellationToken) == caseId ? Results.Ok(files) : Unavailable();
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
        CancellationToken cancellationToken)
    {
        AssignmentFileScope scope = new(assignmentId, Required(tenant).AccountId, assignments);
        return await scope.ActiveCaseAsync(cancellationToken) is { } caseId
            ? await StoreAsync(
                caseId, $"/api/assignments/{assignmentId}/attachments", http, cases, database, tenant, store,
                scanner, audit, clock, loggers, cancellationToken, scope)
            : Unavailable();
    }

    private static async Task<IResult> DownloadOwnAsync(
        Guid assignmentId,
        Guid attachmentId,
        HttpContext http,
        IAssignmentAccess assignments,
        DocDbContext database,
        ICurrentTenant tenant,
        IPrivateFileStore store,
        IDisclosureAudit disclosures,
        IHostEnvironment environment,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        AssignmentFileScope scope = new(assignmentId, Required(tenant).AccountId, assignments);
        if (await scope.ActiveCaseAsync(cancellationToken) is not { } caseId)
        {
            return Unavailable();
        }

        return await DownloadAsync(
            caseId, attachmentId, http, database, tenant, store, disclosures, environment, loggers,
            cancellationToken, scope);
    }

    private sealed record AssignmentFileScope(Guid AssignmentId, Guid AccountId, IAssignmentAccess Access)
    {
        internal Task<Guid?> ActiveCaseAsync(CancellationToken cancellationToken, DbTransaction? transaction = null) =>
            Access.FindActiveCaseAsync(AssignmentId, AccountId, cancellationToken, transaction);
    }
}
