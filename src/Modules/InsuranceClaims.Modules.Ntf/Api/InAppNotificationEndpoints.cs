using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Ntf.Notifications;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace InsuranceClaims.Modules.Ntf.Api;

internal static class InAppNotificationEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        MapInbox(endpoints.MapGroup("/api/notifications")
            .RequireTenantContext().RequireAuthorization(AccessPolicies.SignedIn), "Brokerage");
        MapInbox(endpoints.MapGroup("/api/personal/notifications")
            .RequireAuthorization(AccessPolicies.Personal).WithMetadata(new RequiresSessionMetadata()), "Personal");
    }

    private static void MapInbox(RouteGroupBuilder group, string audience)
    {
        group.MapGet("", ListAsync).WithName($"List{audience}Notifications");
        group.MapGet("/unread-count", CountUnreadAsync).WithName($"Count{audience}UnreadNotifications");
        group.MapPost("/{notificationId:guid}/read", MarkReadAsync).WithName($"Mark{audience}NotificationRead");
    }

    private static async Task<IResult> ListAsync(
        HttpContext http, NotificationInbox inbox, CancellationToken token,
        int offset = 0, int limit = 50, bool unreadOnly = false)
    {
        if (inbox.Recipient is not { } recipient)
        {
            return Denied();
        }
        if (offset < 0 || limit is < 1 or > 100 || offset > int.MaxValue - limit)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["pagination"] = ["Offset must be non-negative and limit must be between 1 and 100."],
            });
        }

        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(await inbox.ListAsync(recipient, offset, limit, unreadOnly, token));
    }

    private static async Task<IResult> CountUnreadAsync(HttpContext http, NotificationInbox inbox, CancellationToken token)
    {
        if (inbox.Recipient is not { } recipient)
        {
            return Denied();
        }

        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new InAppUnreadCount(await inbox.UnreadCountAsync(recipient, token)));
    }

    private static async Task<IResult> MarkReadAsync(
        Guid notificationId, HttpContext http, NotificationInbox inbox, CancellationToken token)
    {
        if (inbox.Recipient is not { } recipient)
        {
            return Denied();
        }

        http.Response.Headers.CacheControl = "no-store";
        return await inbox.MarkReadAsync(recipient, notificationId, token)
            ? Results.NoContent()
            : new ApiProblem(StatusCodes.Status404NotFound, "resource_unavailable");
    }

    private static ApiProblem Denied() => new(StatusCodes.Status403Forbidden, "tenant_context_unavailable");
}
