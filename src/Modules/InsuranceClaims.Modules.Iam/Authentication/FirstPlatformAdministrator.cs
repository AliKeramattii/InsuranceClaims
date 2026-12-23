using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Iam.Authentication;

internal sealed class FirstPlatformAdministrator(TimeProvider clock) : IFirstPlatformAdministrator
{
    public async Task<bool> ExistsAsync(DbTransaction transaction, CancellationToken cancellationToken)
    {
        await using IamDbContext database = await JoinAsync(transaction, cancellationToken);
        return await database.PlatformRoleGrants.AnyAsync(cancellationToken);
    }

    public async Task<Guid> GrantAsync(
        DbTransaction transaction, Guid accountId, PlatformAuthorityReferences references, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(references);
        await using IamDbContext database = await JoinAsync(transaction, cancellationToken);
        PlatformRoleGrant grant = new()
        {
            PlatformGrantId = Guid.NewGuid(),
            AccountId = accountId,
            AuthorityDecisionId = references.AuthorityDecisionId,
            OwnerApprovalEvidenceId = references.OwnerApprovalEvidenceId,
            IdentityEvidenceId = references.IdentityEvidenceId,
            RoleCode = PlatformGrants.RoleCode,
            GrantState = "Active",
            EffectiveFrom = clock.GetUtcNow(),
        };
        database.Add(grant);
        await database.SaveChangesAsync(cancellationToken);
        return grant.PlatformGrantId;
    }

    private static async Task<IamDbContext> JoinAsync(DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        IamDbContext database = IamDbContext.Create(transaction.Connection
            ?? throw new InvalidOperationException("The transaction has already ended."));
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        return database;
    }
}
