using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Iam.Authentication;

/// <remarks>The database is taken from <c>services</c> only when used, as in <see cref="StaffPasswordReset"/>.</remarks>
internal sealed class StaffAccountDirectory(IServiceProvider services) : IStaffAccountDirectory, IPlatformStaffAccountDirectory
{
    private const string Active = "Active";

    private IamDbContext Accounts => services.GetRequiredService<IamDbContext>();

    public async Task<Guid?> FindActiveAccountAsync(string loginIdentifier, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(loginIdentifier);
        string key = StaffSignIn.NormalizeLogin(loginIdentifier);
        IamDbContext database = Accounts;

        return await (
            from staff in database.StaffCredentials.AsNoTracking()
            join account in database.Accounts on staff.AccountId equals account.AccountId
            where staff.LoginIdentifierKey == key && staff.RevokedAt == null && staff.CredentialState == Active
                && account.AccountStatus == Active
            select (Guid?)account.AccountId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> HasAnyActiveStaffAsync(
        IReadOnlyCollection<Guid> accountIds, DbTransaction transaction, CancellationToken cancellationToken)
    {
        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The operation needs an active transaction.");
        await using IamDbContext database = IamDbContext.Create(connection);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        Guid[] ids = [.. accountIds];

        return await (
            from staff in database.StaffCredentials.FromSqlRaw("SELECT * FROM dbo.Iam_StaffCredential WITH (HOLDLOCK)")
            join account in database.Accounts.FromSqlRaw("SELECT * FROM dbo.Iam_Account WITH (HOLDLOCK)")
                on staff.AccountId equals account.AccountId
            where ids.Contains(account.AccountId) && account.AccountStatus == Active
                && staff.RevokedAt == null && staff.CredentialState == Active
            select account.AccountId)
            .AnyAsync(cancellationToken);
    }

    public async Task<bool> IsLoginInUseAsync(string loginIdentifier, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(loginIdentifier);
        string key = StaffSignIn.NormalizeLogin(loginIdentifier);
        return await Accounts.StaffCredentials.AsNoTracking()
            .AnyAsync(x => x.LoginIdentifierKey == key && x.RevokedAt == null, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> FindLoginsAsync(
        IReadOnlyCollection<Guid> accountIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accountIds);
        Guid[] ids = [.. accountIds.Distinct()];
        var credentials = await Accounts.StaffCredentials.AsNoTracking()
            .Where(x => ids.Contains(x.AccountId) && x.RevokedAt == null)
            .Select(x => new { x.AccountId, x.LoginIdentifierKey })
            .ToListAsync(cancellationToken);

        return credentials
            .GroupBy(x => x.AccountId)
            .ToDictionary(x => x.Key, x => x.Select(c => c.LoginIdentifierKey).Order(StringComparer.Ordinal).First());
    }

    public async Task<IReadOnlyList<PlatformStaffAccount>> ListAsync(int offset, int limit, CancellationToken cancellationToken)
    {
        PlatformStaffAccount[] accounts = await StaffAccountSummaries(Accounts)
            .OrderBy(x => x.AccountId).Skip(offset).Take(limit).ToArrayAsync(cancellationToken);
        if (accounts.Length == 0)
        {
            return accounts;
        }

        var logins = await FindLoginsAsync([.. accounts.Select(x => x.AccountId)], cancellationToken);
        return [.. accounts.Select(x => x with { LoginIdentifier = logins.GetValueOrDefault(x.AccountId) })];
    }

    public async Task<PlatformStaffAccount?> FindAsync(Guid accountId, CancellationToken cancellationToken)
    {
        PlatformStaffAccount? account = await StaffAccountSummaries(Accounts)
            .SingleOrDefaultAsync(x => x.AccountId == accountId, cancellationToken);
        if (account is null)
        {
            return null;
        }

        var logins = await FindLoginsAsync([accountId], cancellationToken);
        return account with { LoginIdentifier = logins.GetValueOrDefault(accountId) };
    }

    internal static IQueryable<PlatformStaffAccount> StaffAccountSummaries(IamDbContext database) =>
        database.Accounts.AsNoTracking()
            .Where(account => database.StaffCredentials.Any(credential => credential.AccountId == account.AccountId))
            .Select(account => new PlatformStaffAccount
            {
                AccountId = account.AccountId,
                AccountStatus = account.AccountStatus,
            });
}
