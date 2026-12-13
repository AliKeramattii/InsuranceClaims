using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class ClaimDraftEndpoints
{
    private static async Task<IResult> ListDraftItemsAsync(Guid caseId, Guid requestId, HttpContext http,
        ClmDbContext database, ICaseDirectory cases, CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (await cases.LockAsync(caseId, transaction.GetDbTransaction(), cancellationToken) is null)
        {
            return Unavailable();
        }

        CurrentDraft? draft = await ReadDraftAsync(database, caseId, requestId, cancellationToken);
        if (draft is null)
        {
            return Unavailable();
        }
        List<ClaimDraftItemResponse> items = await DraftItems(database, draft.Version).AsNoTracking()
            .OrderBy(x => x.Position).ThenBy(x => x.ItemId)
            .Select(x => new ClaimDraftItemResponse(x.ItemId, x.Description, x.AffectedPartyId))
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        SetETag(http, VersionOf(draft.Request));
        return Results.Ok(new ClaimDraftItemsResponse(items));
    }

    private static async Task<IResult> ReplaceDraftItemsAsync(Guid caseId, Guid requestId, ReplaceClaimDraftItemsInput body,
        HttpContext http, ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant, IAuditTrail audit,
        IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (body.Items is null || body.Items.Any(item => item is null || item.ItemId == Guid.Empty
            || item.AffectedPartyId == Guid.Empty || !ValidDescription(item.Description)))
        {
            return InvalidItems("Each item needs a description of 1 to 500 characters and valid optional identifiers.");
        }
        ClaimDraftItemInput[] wanted = [.. body.Items.Select(item => item!)];
        Guid[] suppliedIds = [.. wanted.Where(x => x.ItemId.HasValue).Select(x => x.ItemId!.Value)];
        HashSet<Guid> existingIds = [.. suppliedIds];
        if (existingIds.Count != suppliedIds.Length)
        {
            return InvalidItems("An existing item may appear only once.");
        }

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        CaseStatus? parent = await cases.LockAsync(caseId, transaction.GetDbTransaction(), cancellationToken);
        ClaimRequest? request = await database.Requests.SingleOrDefaultAsync(
            x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        if (parent is null || request is null)
        {
            return Unavailable();
        }
        if (Precondition(http, request) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open" || request.State != Draft)
        {
            return Conflict("claim_not_editable");
        }

        ClaimVersion version = await database.Versions.SingleAsync(x => x.CaseId == caseId && x.RequestId == requestId
            && x.VersionNumber == InitialVersion, cancellationToken);
        Dictionary<Guid, ClaimDraftItem> stored = await DraftItems(database, version)
            .ToDictionaryAsync(x => x.ItemId, cancellationToken);
        if (existingIds.Any(id => !stored.ContainsKey(id)))
        {
            return InvalidItems("An item identifier must belong to this draft.");
        }

        Guid[] parties = [.. wanted.Where(item => item.AffectedPartyId.HasValue)
            .Select(item => item.AffectedPartyId!.Value).Distinct()];
        if (!await cases.AreAllPartiesAsync(caseId, parties, cancellationToken))
        {
            return InvalidItems("Each affected party must belong to this case.");
        }

        database.DraftItems.RemoveRange(stored.Values.Where(item => !existingIds.Contains(item.ItemId)));
        List<ClaimDraftItemResponse> response = [];
        for (int position = 0; position < wanted.Length; position++)
        {
            ClaimDraftItemInput input = wanted[position];
            string description = input.Description!.Trim();
            ClaimDraftItem item;
            if (input.ItemId is { } id)
            {
                item = stored[id];
            }
            else
            {
                item = new ClaimDraftItem
                {
                    OwnerTenantId = version.OwnerTenantId, CaseId = caseId, RequestId = requestId,
                    ClaimVersionNumber = version.VersionNumber, ItemId = Guid.NewGuid(), Description = description,
                };
                database.DraftItems.Add(item);
            }
            item.Position = position + 1;
            item.Description = description;
            item.AffectedPartyId = input.AffectedPartyId;
            response.Add(new ClaimDraftItemResponse(item.ItemId, item.Description, item.AffectedPartyId));
        }

        http.Response.Headers.CacheControl = "no-store";
        return await SaveDraftChangeAsync(transaction, database, request, version, http, Tenant(tenant),
            "ClaimDraft.ReplaceItems", "ClaimDraftItemsChanged", audit, ledger, clock, cancellationToken,
            new ClaimDraftItemsResponse(response));
    }

    private static IQueryable<ClaimDraftItem> DraftItems(ClmDbContext database, ClaimVersion version) =>
        database.DraftItems.Where(x => x.CaseId == version.CaseId && x.RequestId == version.RequestId
            && x.ClaimVersionNumber == version.VersionNumber);

    private static ApiProblem InvalidItems(string error) =>
        ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["items"] = [error] });

    private static bool ValidDescription(string? description) =>
        description?.Trim() is { Length: > 0 and <= 500 } text && !text.Any(char.IsControl);
}

internal sealed record ReplaceClaimDraftItemsInput(IReadOnlyList<ClaimDraftItemInput?>? Items);
internal sealed record ClaimDraftItemInput(Guid? ItemId, string? Description, Guid? AffectedPartyId);
internal sealed record ClaimDraftItemResponse(Guid ItemId, string Description, Guid? AffectedPartyId);
internal sealed record ClaimDraftItemsResponse(IReadOnlyList<ClaimDraftItemResponse> Items);
