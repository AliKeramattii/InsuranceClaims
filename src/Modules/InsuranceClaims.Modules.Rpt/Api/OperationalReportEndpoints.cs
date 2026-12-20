using System.Globalization;
using System.Security.Claims;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Rpt.Api;

internal static class OperationalReportEndpoints
{
    private const int DefaultLimit = 50;
    private const int MaximumLimit = 100;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var brokerage = endpoints.MapGroup("/api/reports").RequireTenantContext();
        var platform = endpoints.MapGroup("/api/platform/reports")
            .RequireAuthorization(PlatformOrganizationAccess.Policy).WithMetadata(new RequiresSessionMetadata());

        MapReport(brokerage, "cases", OperationalReportKind.Cases, OperationalReportAudience.Brokerage)
            .RequirePermission(TenantOperations.ReadCase);
        MapReport(brokerage, "assessments", OperationalReportKind.Assessments, OperationalReportAudience.Brokerage)
            .RequirePermission(TenantOperations.ReadAssessment);
        MapReport(brokerage, "referrals", OperationalReportKind.Referrals, OperationalReportAudience.Brokerage)
            .RequirePermission(TenantOperations.ReadClaimDrafts);
        MapReport(brokerage, "payments", OperationalReportKind.Payments, OperationalReportAudience.Brokerage)
            .RequirePermission(TenantOperations.ReadClaimFinancials);

        MapReport(platform, "cases", OperationalReportKind.Cases, OperationalReportAudience.Platform);
        MapReport(platform, "assessments", OperationalReportKind.Assessments, OperationalReportAudience.Platform);
        MapReport(platform, "referrals", OperationalReportKind.Referrals, OperationalReportAudience.Platform);
        MapReport(platform, "payments", OperationalReportKind.Payments, OperationalReportAudience.Platform);

        MapReport(endpoints.MapGroup("/api/assessor/reports").RequireTenantContext(), "assessments",
            OperationalReportKind.Assessments, OperationalReportAudience.Assessor)
            .RequirePermission(TenantOperations.WorkOnAssignments);
        MapReport(endpoints.MapGroup("/api/insurer/reports"), "referrals", OperationalReportKind.Referrals,
            OperationalReportAudience.Insurer).RequireInsurerPermission(TenantOperations.ReadInsurerClaimReferrals);
    }

    private static RouteHandlerBuilder MapReport(RouteGroupBuilder group, string path, OperationalReportKind kind,
        OperationalReportAudience audience) =>
        group.MapGet(path, ([AsParameters] ReportFilter filter, HttpContext http, TimeProvider clock, CancellationToken token) =>
            ReadAsync(kind, audience, filter, http, clock, token)).WithName($"Get{audience}{kind}Report");

    private static async Task<IResult> ReadAsync(OperationalReportKind kind, OperationalReportAudience audience,
        ReportFilter filter, HttpContext http, TimeProvider clock, CancellationToken token)
    {
        IServiceProvider services = http.RequestServices;
        IOperationalReportSource source = services.GetRequiredKeyedService<IOperationalReportSource>(kind);
        Dictionary<string, string[]> errors = [];
        DateTimeOffset? from = Boundary(filter.From, "from", errors);
        DateTimeOffset? before = Boundary(filter.Before, "before", errors);
        if (from >= before)
        {
            errors["before"] = ["Must be after from."];
        }
        if (filter.State is not null && !source.States.Contains(filter.State, StringComparer.Ordinal))
        {
            errors["state"] = ["Must be a current state of this report's workflow."];
        }
        if (filter.Id == Guid.Empty)
        {
            errors["id"] = ["Must be a non-empty report record identifier."];
        }

        int offset = filter.Offset ?? 0;
        int limit = filter.Limit ?? DefaultLimit;
        if (offset < 0 || limit is < 1 or > MaximumLimit || offset > int.MaxValue - limit)
        {
            errors["pagination"] = ["Offset must be non-negative and limit must be between 1 and 100."];
        }
        bool platform = audience == OperationalReportAudience.Platform;
        if (filter.BrokerageOrganizationId is Guid brokerageId && (!platform || brokerageId == Guid.Empty))
        {
            errors["brokerageOrganizationId"] = ["Requires a platform report and a brokerage identifier."];
        }
        if (filter.InsurerOrganizationId is Guid insurerId
            && (!platform || kind is not (OperationalReportKind.Referrals or OperationalReportKind.Payments) || insurerId == Guid.Empty))
        {
            errors["insurerOrganizationId"] = ["Requires a platform referral or payment report and an insurer identifier."];
        }
        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        DateTimeOffset now = clock.GetUtcNow();
        Guid account = Guid.Parse(http.User.FindFirstValue(SessionClaimTypes.AccountId)!);
        Guid? tenantId = null;
        Guid? insurerOrganization = filter.InsurerOrganizationId;
        Guid? actingOrganization = null;
        if (audience is OperationalReportAudience.Brokerage or OperationalReportAudience.Assessor)
        {
            var tenant = services.GetRequiredService<ICurrentTenant>().Context!;
            tenantId = tenant.TenantId;
            actingOrganization = tenant.OrganizationId;
        }
        else if (audience == OperationalReportAudience.Insurer)
        {
            insurerOrganization = services.GetRequiredService<ICurrentInsurer>().Context!.OrganizationId;
            actingOrganization = insurerOrganization;
        }
        else if (filter.BrokerageOrganizationId is Guid owner)
        {
            tenantId = await services.GetRequiredService<IBrokerageTenantDirectory>().FindTenantAsync(owner, token);
            if (tenantId is null)
            {
                return new ApiProblem(StatusCodes.Status404NotFound, "resource_unavailable");
            }
        }

        var scope = new OperationalReportScope(audience, tenantId, insurerOrganization,
            audience == OperationalReportAudience.Assessor ? account : null, now);
        IQueryable<OperationalReportFact> rows = await source.QueryAsync(scope, token);
        rows = Filter(rows, from, before, filter.State, filter.Id);
        bool payments = kind == OperationalReportKind.Payments;
        var totals = await Totals(rows, payments).ToListAsync(token);
        var page = await Page(rows, offset, limit).ToListAsync(token);

        IDisclosureAudit audit = services.GetRequiredService<IDisclosureAudit>();
        await audit.RecordDisclosureAsync(new AuditEffect($"OperationalReport.{kind}.Read", account, tenantId,
            actingOrganization, $"{kind}Report", tenantId ?? insurerOrganization ?? Guid.Empty)
        {
            AuditKind = "SensitiveAccess",
        }, token);
        http.Response.Headers.CacheControl = "no-store";

        return Results.Ok(new OperationalReportResponse(now,
            totals.Select(x => new StateCount(x.State, x.Count)).ToArray(),
            payments ? Rials(totals.Sum(x => x.ValidAmountRials ?? 0)) : null,
            page.Take(limit).Select(x => new ReportItem(x.Id, x.State, x.RecordedAt, x.PaymentDate,
                Rials(x.ValidAmountRials), platform ? x.OwnerTenantId : null)).ToArray(),
            page.Count > limit ? offset + limit : null,
            WithinExportLimits(from, before, totals.Sum(x => x.Count))));
    }

    // A size check on the full authorized result. It never grants permission to generate a file.
    internal static bool WithinExportLimits(DateTimeOffset? from, DateTimeOffset? before, long count) =>
        from is { } start && before is { } end && start < end && end - start <= TimeSpan.FromDays(31)
        && count is >= 0 and <= 1_000;

    internal static IQueryable<OperationalReportFact> Filter(IQueryable<OperationalReportFact> source,
        DateTimeOffset? from, DateTimeOffset? before, string? state, Guid? id = null)
    {
        if (from is { } start)
        {
            source = source.Where(x => x.RecordedAt >= start);
        }
        if (before is { } end)
        {
            source = source.Where(x => x.RecordedAt < end);
        }
        if (state is not null)
        {
            source = source.Where(x => x.State == state);
        }
        return id is null ? source : source.Where(x => x.Id == id);
    }

    internal static IQueryable<StateTotal> Totals(IQueryable<OperationalReportFact> source, bool payments)
    {
        var groups = source.GroupBy(x => x.State).OrderBy(group => group.Key);
        return payments
            ? groups.Select(group => new StateTotal(group.Key, group.LongCount(), group.Sum(x => x.ValidAmountRials)))
            : groups.Select(group => new StateTotal(group.Key, group.LongCount(), null));
    }

    internal static IQueryable<OperationalReportFact> Page(IQueryable<OperationalReportFact> source, int offset, int limit) =>
        source.OrderByDescending(x => x.RecordedAt).ThenBy(x => x.OwnerTenantId).ThenBy(x => x.CaseId).ThenBy(x => x.Id)
            .ThenBy(x => x.RequestId)
            .Skip(offset).Take(limit + 1);

    private static string? Rials(decimal? value) => value?.ToString("0", CultureInfo.InvariantCulture);

    private static DateTimeOffset? Boundary(string? value, string field, Dictionary<string, string[]> errors)
    {
        if (value is null)
        {
            return null;
        }
        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
        {
            return new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        }
        errors[field] = ["Must be a UTC date in yyyy-MM-dd format."];
        return null;
    }
}

internal sealed record ReportFilter(string? From, string? Before, string? State, int? Offset, int? Limit,
    Guid? BrokerageOrganizationId, Guid? InsurerOrganizationId, Guid? Id);
internal sealed record StateTotal(string State, long Count, decimal? ValidAmountRials);
internal sealed record StateCount(string State, long Count);
internal sealed record ReportItem(Guid Id, string State, DateTimeOffset RecordedAt, DateOnly? PaymentDate,
    string? AmountRials, Guid? OwnerTenantId);
internal sealed record OperationalReportResponse(DateTimeOffset GeneratedAt, IReadOnlyList<StateCount> Counts,
    string? ValidAmountRials, IReadOnlyList<ReportItem> Items, int? NextOffset, bool WithinExportLimits);
