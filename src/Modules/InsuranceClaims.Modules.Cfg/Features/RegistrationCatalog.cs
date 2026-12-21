using System.Data.Common;
using InsuranceClaims.Modules.Cfg.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Cfg.Features;

internal sealed class RegistrationCatalog : IRegistrationCatalog
{
    public async Task<RegistrationOptions> ReadAsync(Guid tenantId, DateTimeOffset at,
        DbTransaction transaction, CancellationToken token)
    {
        if (tenantId == Guid.Empty) return new([], []);
        await using var db = new CfgDbContext(ModulePersistence.Options<CfgDbContext>(
            transaction.Connection!, CfgDbContext.TablePrefix), null);
        await db.Database.UseTransactionAsync(transaction, token);
        var rows = await db.CatalogRevisions.FromSql($"""
            SELECT * FROM dbo.Cfg_CatalogRevision WITH (HOLDLOCK)
            WHERE ScopeId IN ({Guid.Empty}, {tenantId}) AND EffectiveFrom <= {at}
            """).AsNoTracking().OrderByDescending(x => x.Revision).ToArrayAsync(token);
        string[] Options(string catalog) => CatalogEndpoints.Known(catalog)
            .Where(code => Allows(rows, tenantId, catalog, code, at)).ToArray();
        return new(Options("AccidentKind"), Options("LossKind"));
    }

    public async Task<bool> AllowsAsync(Guid tenantId, string accident, string loss, DateTimeOffset at,
        DbTransaction transaction, CancellationToken token)
    {
        var options = await ReadAsync(tenantId, at, transaction, token);
        return options.AccidentKinds.Contains(accident) && options.LossKinds.Contains(loss);
    }

    internal static bool Allows(IEnumerable<CatalogRevision> rows, Guid tenant, string catalog, string code, DateTimeOffset at)
    {
        var history = rows.Where(x => x.Catalog == catalog && x.EffectiveFrom <= at).ToArray();
        var central = CatalogEndpoints.Active(history, at);
        // Until first publication the existing registration contract governs that catalog.
        if (central == null) return true;
        var local = history.FirstOrDefault(x => x.ScopeId == tenant);
        return central.Codes.Split(',').Contains(code, StringComparer.Ordinal)
            && (local == null || local.Codes.Split(',').Contains(code, StringComparer.Ordinal));
    }
}
