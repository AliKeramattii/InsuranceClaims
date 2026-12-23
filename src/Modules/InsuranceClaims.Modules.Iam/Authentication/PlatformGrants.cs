using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Iam.Authentication;

internal sealed class PlatformGrants(IamDbContext database, TimeProvider clock)
{
    internal const string RoleCode = "PlatformSuperAdmin";

    internal Task<Guid?> FindCurrentAsync(Guid accountId, CancellationToken token)
    {
        DateTimeOffset now = clock.GetUtcNow();
        return database.PlatformRoleGrants.AsNoTracking()
            .Where(x => x.AccountId == accountId && x.RoleCode == RoleCode && x.GrantState == "Active"
                && x.EffectiveFrom <= now && (x.EffectiveUntil == null || x.EffectiveUntil > now))
            .Select(x => (Guid?)x.PlatformGrantId)
            .SingleOrDefaultAsync(token);
    }
}
