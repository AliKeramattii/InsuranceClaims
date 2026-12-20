using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Iam.Authentication;

internal sealed class PersonalAudience(TimeProvider clock) : IPersonalAudience
{
    public async Task<Guid[]> ActiveAsync(Guid[] accounts, DbTransaction transaction, CancellationToken token)
    {
        await using var db = IamDbContext.Create(transaction.Connection!);
        await db.Database.UseTransactionAsync(transaction, token);
        var now = clock.GetUtcNow();
        return await db.Accounts.FromSqlRaw("SELECT * FROM dbo.Iam_Account WITH (HOLDLOCK)")
            .Where(x => accounts.Contains(x.AccountId) && x.AccountStatus == "Active"
                && db.PhoneCredentials.Any(p => p.AccountId == x.AccountId && p.BindingState == "Current"
                    && p.RevokedAt == null && p.VerifiedAt <= now && (p.ValidFrom == null || p.ValidFrom <= now)))
            .Select(x => x.AccountId).ToArrayAsync(token);
    }
}
