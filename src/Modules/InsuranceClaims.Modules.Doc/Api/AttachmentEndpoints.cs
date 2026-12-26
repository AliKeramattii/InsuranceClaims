using System.Data;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Doc.Files;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace InsuranceClaims.Modules.Doc.Api;

/// <summary>
/// Private attachments of a case (AC-T032-10). A new file is in quarantine until a scan result says
/// it is clean. Bytes leave only through the download here, after the caller's right is checked again
/// and the disclosure is recorded. The queries carry no tenant condition of their own:
/// <see cref="DocDbContext"/> applies it. Contract: wwwroot/openapi/cases.json in the host.
/// </summary>
internal static partial class AttachmentEndpoints
{
    internal const int ListLimit = 100;
    internal const string UploadAction = "Document.UploadAttachment";
    internal const string ScanAction = "Document.RecordScanResult";
    internal const string DownloadAction = "Document.Download";
    internal const string ScannerActor = "FileScanner";

    private const string ResourceKind = "Document";
    private const string Category = "CaseAttachment";
    private const string Current = "Current";
    private const string Quarantined = "Quarantined";
    private const string Available = "Available";

    internal static void Map(RouteGroupBuilder attachments)
    {
        attachments.MapGet("", ListAsync)
            .WithName("ListCaseAttachments")
            .RequirePermission(TenantOperations.ReadCase);
        attachments.MapPost("", UploadAsync)
            .WithName("UploadCaseAttachment")
            .RequirePermission(TenantOperations.UpdateDraftCase);
        attachments.MapGet("{attachmentId:guid}/content", DownloadCaseAsync)
            .WithName("DownloadCaseAttachment")
            .RequirePermission(TenantOperations.ReadCase);
    }

    private static async Task<IResult> ListAsync(
        Guid caseId, int? offset, int? limit, ICaseDirectory cases, DocDbContext database, CancellationToken cancellationToken)
    {
        if (PageProblem(offset, limit) is { } invalid)
        {
            return invalid;
        }

        return await cases.FindAsync(caseId, cancellationToken) is null
            ? Unavailable()
            : Results.Ok(await AttachmentsAsync(database, caseId, offset, limit, cancellationToken));
    }

    /// <summary>The same limits as the list of cases.</summary>
    private static ApiProblem? PageProblem(int? offset, int? limit)
    {
        Dictionary<string, string[]> errors = [];
        if (offset is < 0)
        {
            errors["offset"] = ["Must be zero or greater."];
        }

        if (limit is < 1 or > ListLimit)
        {
            errors["limit"] = [$"Must be between 1 and {ListLimit}."];
        }

        return errors.Count > 0 ? ApiProblem.InvalidFields(errors) : null;
    }

    private static async Task<AttachmentListResponse> AttachmentsAsync(DocDbContext database, Guid caseId,
        int? offset, int? limit, CancellationToken cancellationToken, AssignmentFileScope? assignment = null)
    {
        int start = offset ?? 0;
        int size = limit ?? ListLimit;
        Guid? sourceAssignment = assignment?.AssignmentId;
        Guid? uploadedBy = assignment?.AccountId;
        var matching =
            from document in database.Documents.AsNoTracking()
            where document.CaseId == caseId && document.DocumentCategory != DocumentRequestSubmission.DocumentCategory
                && (sourceAssignment == null || document.SourceAssignmentId == sourceAssignment)
            join version in database.DocumentVersions
                on new { document.OwnerTenantId, document.CaseId, document.DocumentId, VersionId = document.CurrentVersionId }
                equals new { version.OwnerTenantId, version.CaseId, version.DocumentId, VersionId = (Guid?)version.VersionId }
            where uploadedBy == null || version.CreatedByAccountId == uploadedBy
            join file in database.FileObjects
                on new { version.OwnerTenantId, version.CaseId, version.FileId } equals new { file.OwnerTenantId, file.CaseId, file.FileId }
            select new
            {
                document.DocumentId,
                version.VersionId,
                version.DisplayName,
                file.ValidatedMediaType,
                file.ByteLength,
                file.AvailabilityState,
                document.CreatedAt,
            };
        // One extra row tells whether another page follows.
        var rows = await matching
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.DocumentId)
            .Skip(start).Take(size + 1)
            .ToListAsync(cancellationToken);
        bool more = rows.Count > size;
        // The last page already shows how many there are; any other page asks, with the same conditions.
        int total = !more && (rows.Count > 0 || start == 0)
            ? start + rows.Count
            : await matching.CountAsync(cancellationToken);

        return new AttachmentListResponse(
            [.. rows.Take(size).Select(x => new AttachmentResponse(
                x.DocumentId, x.DisplayName, x.ValidatedMediaType, x.ByteLength,
                StateOf(x.AvailabilityState), x.CreatedAt, x.VersionId))],
            more && start <= int.MaxValue - size ? start + size : null,
            total);
    }

    /// <summary>
    /// The body is the file itself; Content-Type gives its type and Content-Disposition its name.
    /// Everything is checked before the file is stored.
    /// </summary>
    private static Task<IResult> UploadAsync(
        Guid caseId,
        HttpContext http,
        ICaseDirectory cases,
        DocDbContext database,
        ICurrentTenant tenant,
        IPrivateFileStore store,
        IFileScanner scanner,
        IAuditTrail audit,
        TimeProvider clock,
        ILoggerFactory loggers,
        CancellationToken cancellationToken) =>
        StoreAsync(
            caseId, $"/api/cases/{caseId}/attachments", http, cases, database, tenant, store, scanner, audit,
            clock, loggers, cancellationToken);

    /// <summary>The same checks and records, whoever adds the file. The caller has checked the right to.</summary>
    private static async Task<IResult> StoreAsync(
        Guid caseId,
        string collection,
        HttpContext http,
        ICaseDirectory cases,
        DocDbContext database,
        ICurrentTenant tenant,
        IPrivateFileStore store,
        IFileScanner scanner,
        IAuditTrail audit,
        TimeProvider clock,
        ILoggerFactory loggers,
        CancellationToken cancellationToken,
        AssignmentFileScope? assignment = null)
    {
        ILogger log = loggers.CreateLogger(typeof(AttachmentEndpoints));
        if (await cases.FindAsync(caseId, cancellationToken) is not { } target)
        {
            return Unavailable();
        }

        if (!target.AcceptsDocuments)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "case_not_accepting_documents");
        }

        TenantContext actor = Required(tenant);
        var (upload, refusal) = await StageUploadAsync(http, store, scanner, actor.TenantId, caseId, actor.AccountId,
            Category, assignment?.AssignmentId, clock, log, cancellationToken);
        if (upload is null)
        {
            return refusal!;
        }

        bool committed = false;
        try
        {
            await using IDbContextTransaction transaction =
                await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var shared = transaction.GetDbTransaction();
            CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
            if (parent is null || (assignment is not null && await assignment.ActiveCaseAsync(cancellationToken, shared) != caseId))
            {
                return Unavailable();
            }
            if (!parent.AcceptsDocuments || (assignment is not null && (parent.State != "Open" || parent.LossKind is not ("Financial" or "Both"))))
            {
                return new ApiProblem(StatusCodes.Status409Conflict, "case_not_accepting_documents");
            }
            await PersistUploadAsync(database, upload, cancellationToken);
            await database.SaveChangesAsync(cancellationToken);
            await audit.AppendAsync(shared, new AuditEffect(UploadAction, actor.AccountId, actor.TenantId,
                actor.OrganizationId, ResourceKind, upload.Document.DocumentId)
            {
                ResourceVersion = upload.Version.VersionId.ToString("N"),
            }, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            committed = true;
        }
        finally
        {
            if (!committed)
            {
                await store.DeleteAsync(upload.File.StorageRef, CancellationToken.None);
            }
        }

        await ScanStoredAsync(database, audit, actor.OrganizationId, scanner, upload, log, cancellationToken);

        return Results.Created($"{collection}/{upload.Document.DocumentId}/content",
            new AttachmentResponse(upload.Document.DocumentId, upload.Version.DisplayName, upload.File.ValidatedMediaType,
                upload.Content.Length, StateOf(upload.File.AvailabilityState), upload.File.CreatedAt, upload.Version.VersionId));
    }

    internal static async Task<(StagedUpload? Upload, IResult? Refusal)> StageUploadAsync(
        HttpContext http, IPrivateFileStore store, IFileScanner scanner, Guid tenantId, Guid caseId, Guid accountId,
        string category, Guid? assignmentId, TimeProvider clock, ILogger log, CancellationToken cancellationToken)
    {
        if (!store.IsConfigured)
        {
            LogNoStore(log);
            return (null, StorageUnavailable());
        }

        if (!scanner.IsConfigured)
        {
            LogNoScanner(log);
            return (null, new ApiProblem(StatusCodes.Status503ServiceUnavailable, "file_scanner_unavailable"));
        }

        if (!MediaTypeHeaderValue.TryParse(http.Request.ContentType, out MediaTypeHeaderValue? declared)
            || AttachmentRules.Find(declared.MediaType.Value) is not { } kind)
        {
            return (null, Unsupported());
        }

        if (NameFrom(http.Request) is not string name)
        {
            return (null, ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["Content-Disposition"] =
                    [$"Must name the file, in at most {AttachmentRules.MaximumNameLength} characters."],
            }));
        }

        if (!kind.Names(name))
        {
            return (null, Unsupported());
        }

        if (http.Request.ContentLength > AttachmentRules.MaximumBytes
            || await ReadLimitedAsync(http.Request.Body, cancellationToken) is not byte[] content)
        {
            return (null, TooLarge());
        }

        if (content.Length == 0)
        {
            return (null, ApiProblem.InvalidFields(
                new Dictionary<string, string[]> { ["body"] = ["The file is empty."] }));
        }

        // The declared type is only the caller's word; the content must agree.
        if (!kind.Matches(content))
        {
            return (null, Unsupported());
        }

        DateTimeOffset now = clock.GetUtcNow();
        Guid fileId = Guid.NewGuid();
        FileObject file = new()
        {
            OwnerTenantId = tenantId,
            CaseId = caseId,
            FileId = fileId,
            StorageRef = $"{tenantId:N}/{fileId:N}",
            ByteLength = content.Length,
            ValidatedMediaType = kind.MediaType,
            ContentSha256 = SHA256.HashData(content),
            AvailabilityState = Quarantined,
            CreatedAt = now,
        };
        Document document = new()
        {
            OwnerTenantId = tenantId,
            CaseId = caseId,
            DocumentId = Guid.NewGuid(),
            DocumentCategory = category,
            SourceAssignmentId = assignmentId,
            CreatedAt = now,
        };
        DocumentVersion version = new()
        {
            OwnerTenantId = tenantId,
            CaseId = caseId,
            DocumentId = document.DocumentId,
            VersionId = Guid.NewGuid(),
            FileId = fileId,
            VersionDisposition = Current,
            DisplayName = name,
            CreatedByAccountId = accountId,
            CreatedAt = now,
        };

        try
        {
            await store.SaveAsync(file.StorageRef, content, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            LogStoreFailure(log, failure.GetType().Name);
            return (null, StorageUnavailable());
        }

        return (new(file, document, version, content), null);
    }

    internal static async Task PersistUploadAsync(DocDbContext database, StagedUpload upload, CancellationToken token)
    {
        database.AddRange(upload.File, upload.Document, upload.Version);
        await database.SaveChangesAsync(token);
        upload.Document.CurrentVersionId = upload.Version.VersionId;
    }

    internal static async Task ScanStoredAsync(DocDbContext database, IAuditTrail audit, Guid? actingOrganizationId,
        IFileScanner scanner, StagedUpload upload, ILogger log, CancellationToken token)
    {
        if (await ScanAsync(scanner, upload.Content, upload.File.ValidatedMediaType!, log, token) is { } result)
        {
            await RecordScanResultAsync(database, audit, actingOrganizationId, upload.Version, upload.File, result, token);
        }
    }

    internal sealed record StagedUpload(FileObject File, Document Document, DocumentVersion Version, byte[] Content);

    /// <summary>
    /// Null when there is no usable result: the scanner failed, did not decide, or named no evidence.
    /// The file then stays in quarantine.
    /// </summary>
    private static async Task<FileScanResult?> ScanAsync(
        IFileScanner scanner, byte[] content, string mediaType, ILogger log, CancellationToken cancellationToken)
    {
        FileScanResult result;
        try
        {
            result = await scanner.ScanAsync(content, mediaType, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            LogScanFailure(log, failure.GetType().Name);
            return null;
        }

        return result.Verdict is FileScanVerdict.Clean or FileScanVerdict.Rejected
            && result.EvidenceRef is { Length: > 0 and <= 256 } evidence
            && evidence.All(char.IsAscii)
                ? result
                : null;
    }

    /// <summary>The result and its audit record are committed together. Only "clean" releases the file.</summary>
    private static async Task RecordScanResultAsync(
        DocDbContext database,
        IAuditTrail audit,
        Guid? actingOrganizationId,
        DocumentVersion version,
        FileObject file,
        FileScanResult result,
        CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        file.InspectionEvidenceRef = result.EvidenceRef;
        if (result.Verdict == FileScanVerdict.Clean)
        {
            file.AvailabilityState = Available;
        }

        await database.SaveChangesAsync(cancellationToken);
        // The scanner decided, not the person who uploaded.
        await audit.AppendAsync(
            transaction.GetDbTransaction(),
            new AuditEffect(
                ScanAction, null, file.OwnerTenantId, actingOrganizationId, ResourceKind, version.DocumentId)
            {
                ServiceActor = ScannerActor,
                OutcomeCode = result.Verdict.ToString(),
                ResourceVersion = version.VersionId.ToString("N"),
            },
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static Task<IResult> DownloadCaseAsync(Guid caseId, Guid attachmentId, HttpContext http, DocDbContext database,
        ICurrentTenant tenant, IPrivateFileStore store, IDisclosureAudit disclosures, IHostEnvironment environment,
        ILoggerFactory loggers, CancellationToken cancellationToken) =>
        DownloadAsync(caseId, attachmentId, http, database, tenant, store, disclosures, environment, loggers, cancellationToken);

    /// <summary>
    /// Always the whole file; a Range header is ignored. The disclosure is recorded durably before the
    /// first byte, and if it cannot be recorded nothing is sent.
    /// </summary>
    private static async Task<IResult> DownloadAsync(
        Guid caseId,
        Guid attachmentId,
        HttpContext http,
        DocDbContext database,
        ICurrentTenant tenant,
        IPrivateFileStore store,
        IDisclosureAudit disclosures,
        IHostEnvironment environment,
        ILoggerFactory loggers,
        CancellationToken cancellationToken,
        AssignmentFileScope? assignment = null)
    {
        ILogger log = loggers.CreateLogger(typeof(AttachmentEndpoints));
        Guid? sourceAssignment = assignment?.AssignmentId;
        Guid? uploadedBy = assignment?.AccountId;
        var found = await (
            from document in database.Documents.AsNoTracking()
            where document.CaseId == caseId && document.DocumentId == attachmentId
                && document.DocumentCategory != DocumentRequestSubmission.DocumentCategory
                && (sourceAssignment == null || document.SourceAssignmentId == sourceAssignment)
            join version in database.DocumentVersions.AsNoTracking()
                on new { document.OwnerTenantId, document.CaseId, document.DocumentId, VersionId = document.CurrentVersionId }
                equals new { version.OwnerTenantId, version.CaseId, version.DocumentId, VersionId = (Guid?)version.VersionId }
            where uploadedBy == null || version.CreatedByAccountId == uploadedBy
            join file in database.FileObjects.AsNoTracking()
                on new { version.OwnerTenantId, version.CaseId, version.FileId } equals new { file.OwnerTenantId, file.CaseId, file.FileId }
            select new { version.VersionId, version.DisplayName, File = file })
            .SingleOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return Unavailable();
        }

        FileObject stored = found.File;
        if (stored.AvailabilityState != Available
            || DevFileProviders.IsDevScanOutsideDevelopment(stored.InspectionEvidenceRef, environment))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "file_quarantined");
        }

        if (!store.IsConfigured)
        {
            LogNoStore(log);
            return StorageUnavailable();
        }

        byte[]? content;
        try
        {
            content = await store.ReadAsync(stored.StorageRef, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            LogStoreFailure(log, failure.GetType().Name);
            return StorageUnavailable();
        }

        // Only the exact bytes that were inspected may leave.
        if (content is null || !SHA256.HashData(content).AsSpan().SequenceEqual(stored.ContentSha256))
        {
            LogContentMismatch(log, attachmentId);
            return StorageUnavailable();
        }

        if (assignment is not null && await assignment.ActiveCaseAsync(cancellationToken) != caseId)
        {
            return Unavailable();
        }

        TenantContext actor = Required(tenant);
        await disclosures.RecordDisclosureAsync(
            new AuditEffect(
                DownloadAction, actor.AccountId, actor.TenantId, actor.OrganizationId, ResourceKind, attachmentId)
            {
                AuditKind = "SensitiveAccess",
                ResourceVersion = found.VersionId.ToString("N"),
            },
            cancellationToken);

        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.File(content, stored.ValidatedMediaType, found.DisplayName ?? "attachment");
    }

    private static string? NameFrom(HttpRequest request)
    {
        if (!ContentDispositionHeaderValue.TryParse(
            request.Headers.ContentDisposition.ToString(), out ContentDispositionHeaderValue? disposition))
        {
            return null;
        }

        // The encoded form carries names that are not ASCII.
        return AttachmentRules.SafeName(disposition.FileNameStar.HasValue
            ? disposition.FileNameStar.Value
            : HeaderUtilities.RemoveQuotes(disposition.FileName).Value);
    }

    /// <summary>Null as soon as the body is longer than allowed, whatever length it claimed.</summary>
    private static async Task<byte[]?> ReadLimitedAsync(Stream body, CancellationToken cancellationToken)
    {
        using MemoryStream content = new();
        byte[] buffer = new byte[81920];
        int read;
        while ((read = await body.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (content.Length + read > AttachmentRules.MaximumBytes)
            {
                return null;
            }

            content.Write(buffer, 0, read);
        }

        return content.ToArray();
    }

    private static TenantContext Required(ICurrentTenant tenant) =>
        tenant.Context ?? throw new InvalidOperationException("The endpoint ran without a tenant context.");

    private static string StateOf(string availability) => availability == Available ? Available : Quarantined;

    private static ApiProblem Unavailable() => new(StatusCodes.Status404NotFound);

    private static ApiProblem Unsupported() => new(StatusCodes.Status415UnsupportedMediaType);

    private static ApiProblem TooLarge() => new(StatusCodes.Status413PayloadTooLarge);

    private static ApiProblem StorageUnavailable() =>
        new(StatusCodes.Status503ServiceUnavailable, "file_storage_unavailable");

    [LoggerMessage(Level = LogLevel.Error, Message = "A file was refused: no private file store is configured.")]
    private static partial void LogNoStore(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "A file was refused: no file scanner is configured.")]
    private static partial void LogNoScanner(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "The private file store failed ({FailureType}).")]
    private static partial void LogStoreFailure(ILogger logger, string failureType);

    [LoggerMessage(Level = LogLevel.Error,
        Message = "The file scanner failed ({FailureType}); the file stays in quarantine.")]
    private static partial void LogScanFailure(ILogger logger, string failureType);

    [LoggerMessage(Level = LogLevel.Error,
        Message = "The stored content of attachment {AttachmentId} is missing or changed.")]
    private static partial void LogContentMismatch(ILogger logger, Guid attachmentId);
}

internal sealed record AttachmentResponse(
    Guid AttachmentId,
    string? FileName,
    string? MediaType,
    long? SizeBytes,
    string State,
    DateTimeOffset CreatedAt,
    Guid VersionId);

/// <param name="Total">All files the caller may list here, not only this page.</param>
internal sealed record AttachmentListResponse(
    IReadOnlyList<AttachmentResponse> Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? NextOffset,
    int Total);
