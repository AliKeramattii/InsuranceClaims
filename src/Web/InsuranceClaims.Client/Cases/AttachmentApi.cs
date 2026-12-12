using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Cases;

public sealed record AttachmentItem(
    Guid AttachmentId, string? FileName, string? MediaType, long? SizeBytes, string State, DateTimeOffset CreatedAt);

/// <summary>The attachments of a case (wwwroot/openapi/cases.json in the host), called from the same origin.</summary>
public sealed class AttachmentApi(HttpClient http, AuthApi auth)
{
    /// <summary>The limit the server enforces; checked here first only to spare the upload.</summary>
    public const long MaximumBytes = 10 * 1024 * 1024;

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static string ContentPath(Guid caseId, Guid attachmentId) =>
        $"/api/cases/{caseId}/attachments/{attachmentId}/content";

    public async Task<CaseResult<IReadOnlyList<AttachmentItem>>> ListAsync(
        Guid caseId, CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync($"api/cases/{caseId}/attachments", cancellationToken);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return await RefusedAsync<IReadOnlyList<AttachmentItem>>(response, cancellationToken);
            }

            JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            List<AttachmentItem> items = [.. body.GetProperty("items").Deserialize<List<AttachmentItem>>(Web)!];
            return new CaseResult<IReadOnlyList<AttachmentItem>>(items);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, cancellationToken))
        {
            return Offline<IReadOnlyList<AttachmentItem>>();
        }
    }

    /// <summary>Sends the file as the body: its type in Content-Type and its name in Content-Disposition.</summary>
    public async Task<CaseResult<AttachmentItem>> UploadAsync(
        Guid caseId, string fileName, string mediaType, Stream content, CancellationToken cancellationToken = default)
    {
        try
        {
            StreamContent body = new(content);
            body.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
            body.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = fileName };
            using HttpResponseMessage response = await auth.SendProtectedAsync(
                HttpMethod.Post, $"api/cases/{caseId}/attachments", body, null, cancellationToken);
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
        JsonElement? problem = await AuthApi.ReadProblemAsync(response, cancellationToken);
        return new CaseResult<T>(default, null, AuthApi.ErrorOf(problem), null, response.StatusCode);
    }

    private static CaseResult<T> Offline<T>() =>
        new(default, null, new ApiError(ApiError.Network), null, HttpStatusCode.ServiceUnavailable);
}
