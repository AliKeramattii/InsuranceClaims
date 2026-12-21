using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Case.Api;

internal static partial class CaseEndpoints
{
    internal static bool ValidCorrection(RegistrationOptions options, string? oldAccident, string? oldLoss,
        string? accident, string? loss) =>
        (oldAccident == accident || options.AccidentKinds.Contains(accident))
        && (oldLoss == loss || options.LossKinds.Contains(loss));

    private static Task<IResult> BrokerageOptionsAsync(HttpContext http, ICurrentTenant tenant, CancellationToken token) =>
        ReadOptionsAsync(http, Required(tenant).TenantId, null, null, token);

    private static async Task<IResult> PersonalOptionsAsync(HttpContext http, CancellationToken token)
    {
        if (PersonalSessionScope.From(http) is not { } session || session.TenantId == Guid.Empty)
            return new ApiProblem(403, "tenant_context_unavailable");
        return await ReadOptionsAsync(http, session.TenantId, null, null, token);
    }

    private static async Task<IResult> InsurerOptionsAsync(Guid relationshipId, Guid proposalVersionId,
        HttpContext http, ICurrentInsurer current, IOrganizationRelationshipAuthority links, CancellationToken token)
    {
        var insurer = current.Context!.OrganizationId;
        var active = await links.ListActiveRelationshipsForInsurerAsync(insurer, token);
        var choices = active.Where(x => x.RelationshipId == relationshipId && x.ProposalVersionId == proposalVersionId).ToArray();
        if (choices.Length != 1) return Unavailable();
        return await ReadOptionsAsync(http, choices[0].BrokerageTenantId, insurer, choices[0], token);
    }

    private static async Task<IResult> ReadOptionsAsync(HttpContext http, Guid owner, Guid? insurer,
        InsurerRelationshipAccess? choice, CancellationToken token)
    {
        var services = http.RequestServices;
        await using var db = CaseDbContext.ForIntake(services.GetRequiredService<DbContextOptions<CaseDbContext>>(), owner);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var shared = tx.GetDbTransaction();
        if (insurer is Guid sender)
        {
            var link = await services.GetRequiredService<IOrganizationRelationshipAuthority>()
                .LockActiveAsync(owner, sender, shared, token);
            if (link == null || choice == null || link.RelationshipId != choice.RelationshipId
                || link.ProposalVersionId != choice.ProposalVersionId) return Unavailable();
        }
        else if (!await services.GetRequiredService<IBrokerageActivity>().LockActiveAsync(owner, shared, token))
            return Unavailable();
        var options = await services.GetRequiredService<IRegistrationCatalog>()
            .ReadAsync(owner, services.GetRequiredService<TimeProvider>().GetUtcNow(), shared, token);
        await tx.CommitAsync(token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(options);
    }
}
