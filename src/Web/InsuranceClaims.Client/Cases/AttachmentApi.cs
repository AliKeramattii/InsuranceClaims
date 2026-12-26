using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Cases;

public sealed record AttachmentItem(
    Guid AttachmentId, string? FileName, string? MediaType, long? SizeBytes, string State, DateTimeOffset CreatedAt,
    Guid? VersionId = null);

/// <summary>The attachments of a case (wwwroot/openapi/cases.json in the host), called from the same origin.</summary>
public sealed class AttachmentApi(HttpClient http, AuthApi auth)
{
    /// <summary>The limit the server enforces; checked here first only to spare the upload.</summary>
    public const long MaximumBytes = 10 * 1024 * 1024;

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static string ContentPath(Guid caseId, Guid attachmentId, Guid? assignmentId = null) =>
        $"{CollectionPath(caseId, assignmentId)}/{attachmentId}/content";

    private static string CollectionPath(Guid caseId, Guid? assignmentId) => assignmentId is { } id
        ? $"api/assignments/{id}/attachments"
        : $"api/cases/{caseId}/attachments";

    public async Task<CaseResult<byte[]>> PreviewPdfAsync(Guid caseId, Guid attachmentId, CancellationToken token, Guid? assignmentId = null)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(ContentPath(caseId, attachmentId, assignmentId),
                HttpCompletionOption.ResponseHeadersRead, token);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return await RefusedAsync<byte[]>(response, token);
            }

            if (response.Content.Headers.ContentType?.MediaType != "application/pdf"
                || response.Content.Headers.ContentLength is > MaximumBytes)
            {
                return Offline<byte[]>();
            }

            byte[] content = await response.Content.ReadAsByteArrayAsync(token);
            return content.LongLength is > 0 and <= MaximumBytes ? new CaseResult<byte[]>(content) : Offline<byte[]>();
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, token))
        {
            return Offline<byte[]>();
        }
    }

    /// <summary>The most the server gives in one page.</summary>
    private const int LargestPage = 100;

    public async Task<CaseResult<CasePage<AttachmentItem>>> ListAsync(
        Guid caseId, int offset, int limit, CancellationToken cancellationToken = default, Guid? assignmentId = null)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(
                FormattableString.Invariant($"{CollectionPath(caseId, assignmentId)}?offset={offset}&limit={limit}"), cancellationToken);
            return await CaseApi.ReadAsync<CasePage<AttachmentItem>>(response, HttpStatusCode.OK, cancellationToken);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, cancellationToken))
        {
            return Offline<CasePage<AttachmentItem>>();
        }
    }

    /// <summary>Every file, page after page, for a place where one of them is chosen.</summary>
    public async Task<CaseResult<IReadOnlyList<AttachmentItem>>> ListAllAsync(
        Guid caseId, CancellationToken cancellationToken = default, Guid? assignmentId = null)
    {
        List<AttachmentItem> all = [];
        int? next = 0;
        while (next is { } offset)
        {
            CaseResult<CasePage<AttachmentItem>> page =
                await ListAsync(caseId, offset, LargestPage, cancellationToken, assignmentId);
            if (page.Value is not { } value)
            {
                return new CaseResult<IReadOnlyList<AttachmentItem>>(null, null, page.Error, null, page.Status);
            }

            all.AddRange(value.Items);
            next = value.NextOffset > offset ? value.NextOffset : null;
        }

        // A file added meanwhile moves the others on, so one may be answered twice.
        return new CaseResult<IReadOnlyList<AttachmentItem>>([.. all.DistinctBy(x => x.AttachmentId)]);
    }

    /// <summary>Sends the file as the body: its type in Content-Type and its name in Content-Disposition.</summary>
    public async Task<CaseResult<AttachmentItem>> UploadAsync(
        Guid caseId, string fileName, string mediaType, Stream content, CancellationToken cancellationToken = default,
        Guid? assignmentId = null)
    {
        try
        {
            StreamContent body = new(content);
            body.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
            body.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = fileName };
            using HttpResponseMessage response = await auth.SendProtectedAsync(
                HttpMethod.Post, CollectionPath(caseId, assignmentId), body, null, cancellationToken);
            if (response.StatusCode != HttpStatusCode.Created)
            {
                return await RefusedAsync<AttachmentItem>(response, cancellationToken);
            }

            AttachmentItem? item = await response.Content.ReadFromJsonAsync<AttachmentItem>(Web, cancellationToken);
            return item is null
                ? Offline<AttachmentItem>()
                : new CaseResult<AttachmentItem>(item, Status: response.StatusCode);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, cancellationToken))
        {
            return Offline<AttachmentItem>();
        }
    }

    private static async Task<CaseResult<T>> RefusedAsync<T>(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ApiError error = await AuthApi.ReadErrorAsync(response, cancellationToken);
        return new CaseResult<T>(default, null, error, null, response.StatusCode);
    }

    private static CaseResult<T> Offline<T>() =>
        new(default, null, new ApiError(ApiError.Network), null, HttpStatusCode.ServiceUnavailable);
}
