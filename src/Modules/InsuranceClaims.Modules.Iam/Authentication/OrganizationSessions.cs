using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Iam.Authentication;

internal sealed class OrganizationSessions : IOrganizationSessions
{
    public Task RevokeAsync(Guid organizationId, DateTimeOffset revokedAt, DbTransaction transaction,
        CancellationToken token) =>
        RevokeAsync(organizationId, null, revokedAt, "OrganizationSuspended", transaction, token);

    public Task RevokeMembershipAsync(Guid organizationId, Guid membershipId, DateTimeOffset revokedAt,
        DbTransaction transaction, CancellationToken token) =>
        RevokeAsync(organizationId, membershipId, revokedAt, "MembershipChanged", transaction, token);

    private static async Task RevokeAsync(Guid organizationId, Guid? membershipId, DateTimeOffset revokedAt,
        string reason, DbTransaction transaction, CancellationToken token)
    {
        await using var database = IamDbContext.Create(transaction.Connection!);
        await database.Database.UseTransactionAsync(transaction, token);
        await database.ReferenceSessions
            .Where(x => x.ContextKind == "Organization" && x.ActingOrganizationId == organizationId
                && (membershipId == null || x.MembershipId == membershipId)
                && x.SessionState == "Active")
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.SessionState, "Revoked")
                .SetProperty(x => x.RevokedAt, revokedAt)
                .SetProperty(x => x.RevocationReasonCode, reason), token);
    }
}
