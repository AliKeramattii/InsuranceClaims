using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Client.Auth;
using InsuranceClaims.Client.Cases;
using Microsoft.AspNetCore.Components.Forms;

namespace InsuranceClaims.Client.Portal;

internal sealed record Slice<T>(T[] Items, int? NextOffset);
internal sealed record RepresentationReceipt(Guid RequestId);
internal sealed record RepresentationState(string State, string? Status, DateTimeOffset? EffectiveFrom, DateTimeOffset? ExpiresAt);
internal sealed record Tracking(Guid CaseId, string Status, Participant[] Parties);
internal sealed record Participant(string? Side, string[] Roles);
internal sealed record RequestRow(Guid RequestId, string State, DateTimeOffset CreatedAt);
internal sealed record AddressedRequest(Guid RequestId, string State, DateTimeOffset CreatedAt, RequestItem[] Items);
internal sealed record RequestItem(Guid ItemId, string Description, string? Category, bool? IsRequired,
    string ResponseState, DateTimeOffset? SubmittedAt);
internal sealed record Notice(Guid NotificationId, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);
internal sealed record InboxPage(Notice[] Items, int Total);
internal sealed record Unread(int UnreadCount);

internal sealed record RegistrationOptions(string[] AccidentKinds, string[] LossKinds);
internal sealed record IntakeReceipt(Guid IntakeId, string State, Guid? RegisteredCaseId, DateTimeOffset SubmittedAt);
public sealed record Destination(Guid RelationshipId, Guid ProposalVersionId, string BrokerageName);
internal sealed record IntakeHistory(string Outcome, DateTimeOffset RecordedAt, string? Reason = null);
internal sealed record IntakeRow(Guid IntakeId, string State, Guid? RegisteredCaseId, DateTimeOffset SubmittedAt,
    Guid? RelationshipId = null, string? Version = null, string? AccidentKind = null, string? LossKind = null,
    DateTimeOffset? AccidentOccurredAt = null, IntakeHistory[]? Decisions = null,
    string? InsurerName = null, DateTimeOffset? DecidedAt = null);
internal sealed record IntakeList<T>(T[] Items, int? NextOffset = null);

internal sealed class PortalApi(HttpClient http, AuthApi auth)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    internal async Task<CaseResult<T>> ReadAsync<T>(string path, CancellationToken token) where T : class
    {
        try
        {
            using var response = await http.GetAsync(path, token);
            if (response.StatusCode != HttpStatusCode.OK) return await Failure<T>(response, token);
            var data = await response.Content.ReadFromJsonAsync<T>(Json, token);
            return data is null ? Offline<T>() : new(data, CommandHeaders.ReadVersion(response));
        }
        catch (Exception e) when (AuthApi.IsTransportFailure(e, token)) { return Offline<T>(); }
    }

    internal async Task<CaseResult<IntakeReceipt>> IntakeAsync(string path, object input, string? key, string? tag,
        CancellationToken token)
    {
        try
        {
            using var content = JsonContent.Create(input);
            using var response = await auth.SendProtectedAsync(HttpMethod.Post, path, content,
                new CommandHeaders(Version: tag, IdempotencyKey: key).Apply, token);
            if (response.StatusCode != (key == null ? HttpStatusCode.OK : HttpStatusCode.Created))
                return await Failure<IntakeReceipt>(response, token);
            var receipt = await response.Content.ReadFromJsonAsync<IntakeReceipt>(Json, token);
            if (receipt == null || receipt.IntakeId == Guid.Empty || receipt.SubmittedAt == default ||
                receipt.RegisteredCaseId == Guid.Empty || !ValidReceipt(path, receipt))
                return Offline<IntakeReceipt>();
            return new(receipt);
        }
        catch (Exception e) when (AuthApi.IsTransportFailure(e, token)) { return Offline<IntakeReceipt>(); }
    }

    internal static bool ValidReceipt(string path, IntakeReceipt receipt)
    {
        if (path.EndsWith("/personal/registrations", StringComparison.Ordinal))
            return receipt.State == "Registered" && receipt.RegisteredCaseId != null;
        if (path.EndsWith("/decision", StringComparison.Ordinal)
            && !path.EndsWith($"/{receipt.IntakeId}/decision", StringComparison.Ordinal)) return false;
        return receipt.State switch
        {
            "Accepted" => receipt.RegisteredCaseId != null,
            "Pending" or "Rejected" or "DestinationReview" => receipt.RegisteredCaseId == null,
            _ => false,
        };
    }

    internal async Task<CaseResult<RepresentationReceipt>> ApplyAsync(string path, Guid evidenceId, Guid evidenceVersionId,
        Guid request, CancellationToken token)
    {
        try
        {
            using var content = JsonContent.Create(new { evidenceId, evidenceVersionId });
            using var response = await auth.SendProtectedAsync(HttpMethod.Post, path, content,
                new CommandHeaders(IdempotencyKey: request.ToString("N")).Apply, token);
            if (response.StatusCode != HttpStatusCode.Created) return await Failure<RepresentationReceipt>(response, token);
            var receipt = await response.Content.ReadFromJsonAsync<RepresentationReceipt>(Json, token);
            return receipt?.RequestId == request ? new(receipt) : Offline<RepresentationReceipt>();
        }
        catch (Exception e) when (AuthApi.IsTransportFailure(e, token)) { return Offline<RepresentationReceipt>(); }
    }

    internal Task<CaseResult<bool>> MarkAsync(string inbox, Guid id, CancellationToken token) =>
        SendAsync($"{inbox}/{id}/read", null, null, HttpStatusCode.NoContent, token);

    internal async Task<CaseResult<bool>> UploadAsync(string request, Guid item, string version,
        IBrowserFile file, CancellationToken token)
    {
        if (!ValidFile(file)) return new(false, Error: new("invalid_request"), Status: HttpStatusCode.BadRequest);
        try
        {
            using var body = new StreamContent(file.OpenReadStream(AttachmentApi.MaximumBytes, token));
            body.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);
            body.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = file.Name };
            return await SendAsync($"{request}/items/{item}/responses", body, version, HttpStatusCode.Created, token);
        }
        catch (Exception e) when (e is IOException or Microsoft.JSInterop.JSException || AuthApi.IsTransportFailure(e, token))
        {
            return Offline<bool>();
        }
    }

    internal static bool ValidFile(IBrowserFile file) => file.Size is > 0 and <= AttachmentApi.MaximumBytes &&
        (file.ContentType, Path.GetExtension(file.Name).ToLowerInvariant()) is
            ("application/pdf", ".pdf") or ("image/jpeg", ".jpeg" or ".jpg") or ("image/png", ".png");

    private async Task<CaseResult<bool>> SendAsync(string path, HttpContent? body, string? version,
        HttpStatusCode expected, CancellationToken token)
    {
        try
        {
            using var response = await auth.SendProtectedAsync(HttpMethod.Post, path, body,
                new CommandHeaders(Version: version).Apply, token);
            return response.StatusCode == expected ? new(true, Status: expected) : await Failure<bool>(response, token);
        }
        catch (Exception e) when (AuthApi.IsTransportFailure(e, token)) { return Offline<bool>(); }
    }

    private static async Task<CaseResult<T>> Failure<T>(HttpResponseMessage response, CancellationToken token) =>
        new(default, Error: await AuthApi.ReadErrorAsync(response, token), Status: response.StatusCode);

    private static CaseResult<T> Offline<T>() =>
        new(default, Error: new(ApiError.Network), Status: HttpStatusCode.ServiceUnavailable);
}
