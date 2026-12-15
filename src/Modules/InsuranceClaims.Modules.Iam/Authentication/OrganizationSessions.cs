using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Iam.Authentication;

internal sealed class OrganizationSessions : IOrganizationSessions
{
    public async Task RevokeAsync(Guid organizationId, DateTimeOffset revokedAt, DbTransaction transaction,
        CancellationToken token)
    {
        await using var database = IamDbContext.Create(transaction.Connection!);
        await database.Database.UseTransactionAsync(transaction, token);
        await database.ReferenceSessions
            .Where(x => x.ContextKind == "Organization" && x.ActingOrganizationId == organizationId
                && x.SessionState == "Active")
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.SessionState, "Revoked")
                .SetProperty(x => x.RevokedAt, revokedAt)
                .SetProperty(x => x.RevocationReasonCode, "OrganizationSuspended"), token);
    }
}
