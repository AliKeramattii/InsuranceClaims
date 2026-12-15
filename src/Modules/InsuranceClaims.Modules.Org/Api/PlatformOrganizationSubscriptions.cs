using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Org.Api;

internal static partial class PlatformOrganizationEndpoints
{
    private const string SubscriptionKind = "SubscriptionRecord";
    private const string FirstSubscriptionVersion = "\"0\"";

    private static async Task<IResult> ListSubscriptionsAsync(Guid organizationId, int? beforeVersion, HttpContext http,
        OrgDbContext database, IDisclosureAudit audit, CancellationToken token)
    {
        if (beforeVersion is < 1)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["beforeVersion"] = ["Invalid version."] });
        }

        if (await FindTenantAsync(database, organizationId, token) is not Guid tenantId)
        {
            return Unavailable();
        }

        var history = SubscriptionHistory(database, organizationId);
        List<SubscriptionRecord> records = await history
            .Where(x => beforeVersion == null || x.VersionNumber < beforeVersion)
            .Take(PageSize + 1).ToListAsync(token);
        bool more = records.Count > PageSize;
        if (more)
        {
            records.RemoveAt(PageSize);
        }

        await audit.RecordDisclosureAsync(new AuditEffect("PlatformOrganization.ReadSubscription", Actor(http), tenantId,
            null, ResourceKind, organizationId), token);
        http.Response.Headers.CacheControl = "no-store";
        if (beforeVersion is null)
        {
            http.Response.Headers.ETag = SubscriptionTag(records.FirstOrDefault());
        }

        return Results.Ok(new
        {
            items = records.Select(SubscriptionView).ToArray(),
            nextBeforeVersion = more ? records[^1].VersionNumber : (int?)null,
        });
    }

    private static async Task<IResult> RecordSubscriptionAsync(Guid organizationId, RecordSubscription request,
        HttpContext http, OrgDbContext database, IAuditTrail audit, IFreshMfaEvidence mfa, TimeProvider clock, CancellationToken token)
    {
        if (request.PeriodStart is not { } start || request.PeriodEnd is not { } end || start >= end
            || request.DecisionReference == Guid.Empty || request.SubscriptionStatus is not { } status || !IsSubscriptionCode(status))
        {
            return InvalidRequest();
        }

        await using var transaction = await database.Database.BeginTransactionAsync(token);
        // Serializes appends even if this brokerage does not yet have a subscription row.
        if (!await LockOrganization(database, organizationId).AnyAsync(x => x.OrganizationType == Brokerage, token)
            || await FindTenantAsync(database, organizationId, token) is not Guid tenantId)
        {
            return Unavailable();
        }

        SubscriptionRecord? current = await SubscriptionHistory(database, organizationId).FirstOrDefaultAsync(token);
        if (RequireVersion(http, SubscriptionTag(current)) is { } failure)
        {
            return failure;
        }
        if (!await mfa.IsValidAsync(http, PlatformOrganizationAccess.RecordSubscription, token))
        {
            return FreshMfaRequired();
        }

        var record = new SubscriptionRecord
        {
            SubscriptionRecordId = Guid.NewGuid(),
            OrganizationId = organizationId,
            OrganizationType = Brokerage,
            VersionNumber = checked((current?.VersionNumber ?? 0) + 1),
            PeriodStart = start.ToUniversalTime(),
            PeriodEnd = end.ToUniversalTime(),
            SubscriptionStatus = status,
            DecisionReference = request.DecisionReference,
            RecordedAt = clock.GetUtcNow(),
            ActorAccountId = Actor(http),
        };
        database.SubscriptionRecords.Add(record);
        await database.SaveChangesAsync(token);
        await audit.AppendAsync(transaction.GetDbTransaction(),
            new AuditEffect(PlatformOrganizationAccess.RecordSubscription, record.ActorAccountId, tenantId,
                null, SubscriptionKind, record.SubscriptionRecordId) { ResourceVersion = VersionOf(record.RowVersion) }, token);
        await transaction.CommitAsync(token);

        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.ETag = SubscriptionTag(record);
        return Results.Ok(SubscriptionView(record));
    }

    private static IOrderedQueryable<SubscriptionRecord> SubscriptionHistory(OrgDbContext database, Guid organizationId) =>
        database.SubscriptionRecords.AsNoTracking().Where(x => x.OrganizationId == organizationId)
            .OrderByDescending(x => x.VersionNumber);

    private static bool IsSubscriptionCode(string code) =>
        code.Length is > 0 and <= 32 && code.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');

    private static string SubscriptionTag(SubscriptionRecord? record) =>
        record is null ? FirstSubscriptionVersion : TagOf(record.RowVersion);

    private static BrokerageSubscriptionRecord SubscriptionView(SubscriptionRecord record) =>
        new(record.SubscriptionRecordId, record.VersionNumber, record.PeriodStart, record.PeriodEnd,
            record.SubscriptionStatus, record.DecisionReference, record.RecordedAt);
}

internal sealed record RecordSubscription(
    DateTimeOffset? PeriodStart, DateTimeOffset? PeriodEnd, string? SubscriptionStatus, Guid DecisionReference);

internal sealed record BrokerageSubscriptionRecord(
    Guid SubscriptionRecordId, int VersionNumber, DateTimeOffset PeriodStart, DateTimeOffset PeriodEnd,
    string SubscriptionStatus, Guid DecisionReference, DateTimeOffset RecordedAt);
