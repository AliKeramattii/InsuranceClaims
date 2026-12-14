using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal static class MembershipWriteLock
{
    internal static Task AcquireAsync(OrgDbContext database, Guid organizationId, CancellationToken token)
    {
        string resource = $"InsuranceClaims.Members:{organizationId:N}";
        return database.Database.ExecuteSqlAsync($"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock
                @Resource = {resource}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 51000, N'The member lock is held by another request.', 1;
            """, token);
    }
}
