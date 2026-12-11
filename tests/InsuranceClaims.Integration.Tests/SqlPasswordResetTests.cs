using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Host.Bootstrap;
using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Aud.Writing;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The password reset command on the real database, for an administrator made by the bootstrap command.
/// Like the bootstrap tests, each test rebuilds the test database before and after.
/// </summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlPasswordResetTests(SqlSchemaFixture schema) : IAsyncDisposable
{
    private string? rebuilt;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reset_ReplacesThePassword_ClearsTheLock_EndsSessions_AndIsAudited()
    {
        string connectionString = await EmptyDatabaseAsync();
        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        ScriptedOperator admin = await AdministratorAsync(host, connectionString);

        // One finished sign-in, and a second one that is still waiting for its code.
        using HttpClient signedIn = await BrowserAsync(host);
        Assert.Equal(HttpStatusCode.Accepted, await SignInAsync(signedIn, admin.Login, admin.Password));
        Assert.Equal(HttpStatusCode.NoContent, await SubmitCodeAsync(signedIn, host.LatestCode));
        using HttpClient halfway = await BrowserAsync(host);
        Assert.Equal(HttpStatusCode.Accepted, await SignInAsync(halfway, admin.Login, admin.Password));
        string oldSignInCode = host.LatestCode;
        await LockAsync(host, connectionString);
        StaffCredential before = await CredentialAsync(connectionString);

        ResetOperator person = Person(host, connectionString, admin.Login.ToUpperInvariant());
        PasswordResetResult result = await ResetOperator.RunAsync(host.Api, person);

        Assert.Equal(PasswordResetResult.Reset, result);
        string resetCode = host.LatestCode;
        StaffCredential after = await CredentialAsync(connectionString);
        Assert.Equal(0, after.FailedSignInCount);
        Assert.Null(after.LockedUntil);
        Assert.NotEqual(before.PasswordVerifier, after.PasswordVerifier);
        Assert.DoesNotContain(person.NewPassword, after.PasswordVerifier!, StringComparison.Ordinal);

        await using (IamDbContext iam = IamDbContext.Create(connectionString))
        {
            ReferenceSession session = await iam.ReferenceSessions.AsNoTracking().SingleAsync(Cancel);
            Assert.Equal("Revoked", session.SessionState);
            Assert.Equal("PasswordReset", session.RevocationReasonCode);
            Assert.False(await iam.AuthenticationChallenges.AnyAsync(x => x.ChallengeState == "Active", Cancel));
        }

        using HttpResponseMessage oldSession = await signedIn.GetAsync("/api/auth/session", Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, oldSession.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await SubmitCodeAsync(halfway, oldSignInCode));

        List<AuditEnvelope> audit = await AuditAsync(connectionString);
        AuditEnvelope reset = Assert.Single(audit, x => x.ActionCode == "Staff.ResetPassword");
        Assert.Equal("A", reset.EvidenceClass);
        Assert.Equal("SecurityAdministration", reset.AuditKind);
        Assert.Null(reset.ActorAccountId);
        Assert.Equal("PasswordResetCommand", reset.ServiceActor);
        Assert.Equal(after.AccountId, reset.ResourceId);
        AuditEnvelope closed = Assert.Single(audit, x => x.ActionCode == "Session.Closed");
        Assert.Equal("PasswordReset", closed.OutcomeCode);
        Assert.NotNull(closed.OwnerTenantId);

        string recorded = JsonSerializer.Serialize(audit);
        foreach (string written in (string[])[person.Output, host.DevOutput, host.Api.Logs.All, recorded])
        {
            Assert.DoesNotContain(person.NewPassword, written, StringComparison.Ordinal);
        }

        // The Dev provider's own line is the only place the code is written.
        Assert.DoesNotContain(resetCode, person.Output, StringComparison.Ordinal);
        Assert.DoesNotContain($"code: {resetCode}", host.Api.Logs.All, StringComparison.Ordinal);
        Assert.DoesNotContain(admin.Login, person.Output, StringComparison.OrdinalIgnoreCase);

        // Past the wait between two codes, which the revoked sign-in still counts for.
        host.Api.Clock.Advance(TimeSpan.FromMinutes(5));
        using HttpClient fresh = await BrowserAsync(host);
        Assert.Equal(HttpStatusCode.Unauthorized, await SignInAsync(fresh, admin.Login, admin.Password));
        Assert.Equal(HttpStatusCode.Accepted, await SignInAsync(fresh, admin.Login, person.NewPassword));
        Assert.Equal(HttpStatusCode.NoContent, await SubmitCodeAsync(fresh, host.LatestCode));
    }

    [Fact]
    public async Task WrongCode_FiveTimes_ChangesNothing()
    {
        string connectionString = await EmptyDatabaseAsync();
        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        ScriptedOperator admin = await AdministratorAsync(host, connectionString);
        await LockAsync(host, connectionString);
        string before = await SnapshotAsync(connectionString);
        ResetOperator person = new(
            DatabaseName(connectionString), admin.Login, () => host.LatestCode == "000000" ? "000001" : "000000");

        PasswordResetResult result = await ResetOperator.RunAsync(host.Api, person);

        Assert.Equal(PasswordResetResult.Cancelled, result);
        Assert.Equal(PendingPasswordReset.MaxAttempts, person.Asked.Count(x => x == "Code"));
        Assert.Equal(before, await SnapshotAsync(connectionString));
    }

    [Fact]
    public async Task UnknownLogin_SendsNoCode_AndChangesNothing()
    {
        string connectionString = await EmptyDatabaseAsync();
        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        await AdministratorAsync(host, connectionString);
        string before = await SnapshotAsync(connectionString);
        string codesBefore = host.DevOutput;
        ResetOperator person = Person(host, connectionString, "nobody@example.invalid");

        PasswordResetResult result = await ResetOperator.RunAsync(host.Api, person);

        Assert.Equal(PasswordResetResult.Cancelled, result);
        Assert.DoesNotContain("Code", person.Asked);
        Assert.Equal(codesBefore, host.DevOutput);
        Assert.Equal(before, await SnapshotAsync(connectionString));
    }

    [Theory]
    [InlineData("UPDATE dbo.Iam_Account SET AccountStatus = 'Suspended';")]
    [InlineData("UPDATE dbo.Iam_StaffCredential SET CredentialState = 'Suspended';")]
    [InlineData("UPDATE dbo.Iam_PhoneCredential SET VerifiedAt = NULL;")]
    public async Task ASuspendedAccountOrLogin_OrNoVerifiedPhone_CannotBeReset(string change)
    {
        string connectionString = await EmptyDatabaseAsync();
        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        ScriptedOperator admin = await AdministratorAsync(host, connectionString);
        await ExecuteAsync(connectionString, change);
        string before = await SnapshotAsync(connectionString);
        ResetOperator person = Person(host, connectionString, admin.Login);

        Assert.Equal(PasswordResetResult.Cancelled, await ResetOperator.RunAsync(host.Api, person));
        Assert.DoesNotContain("Code", person.Asked);
        Assert.Equal(before, await SnapshotAsync(connectionString));
    }

    [Fact]
    public async Task AnAccountSuspendedWhileTheCodeWasTyped_IsNotReset()
    {
        string connectionString = await EmptyDatabaseAsync();
        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        ScriptedOperator admin = await AdministratorAsync(host, connectionString);
        string before = (await CredentialAsync(connectionString)).PasswordVerifier!;
        ResetOperator person = new(DatabaseName(connectionString), admin.Login, () =>
        {
            ExecuteAsync(connectionString, "UPDATE dbo.Iam_Account SET AccountStatus = 'Suspended';")
                .GetAwaiter().GetResult();
            return host.LatestCode;
        });

        Assert.Equal(PasswordResetResult.Cancelled, await ResetOperator.RunAsync(host.Api, person));
        Assert.Equal(before, (await CredentialAsync(connectionString)).PasswordVerifier);
        Assert.DoesNotContain(await AuditAsync(connectionString), x => x.ActionCode == "Staff.ResetPassword");
    }

    [Fact]
    public async Task AFailedAuditRecord_RollsEverythingBack()
    {
        string connectionString = await EmptyDatabaseAsync();
        string login;
        await using (BootstrapHost first = await BootstrapHost.StartAsync(connectionString))
        {
            login = (await AdministratorAsync(first, connectionString)).Login;
        }

        await using BootstrapHost broken = await BootstrapHost.StartAsync(
            connectionString,
            services => services.AddScoped<IAuditTrail>(provider => new FailingAudit(
                ActivatorUtilities.CreateInstance<AuditTrail>(provider))));
        await LockAsync(broken, connectionString);
        string before = await SnapshotAsync(connectionString);
        ResetOperator person = Person(broken, connectionString, login);

        Assert.Equal(PasswordResetResult.Failed, await ResetOperator.RunAsync(broken.Api, person));
        Assert.DoesNotContain(FailingAudit.Message, person.Output, StringComparison.Ordinal);
        Assert.Equal(before, await SnapshotAsync(connectionString));
    }

    public async ValueTask DisposeAsync()
    {
        if (rebuilt is not null)
        {
            await RebuildAsync(rebuilt, CancellationToken.None);
        }
    }

    private async Task<string> EmptyDatabaseAsync()
    {
        rebuilt = schema.RequireConnectionString();
        await RebuildAsync(rebuilt, Cancel);
        return rebuilt;
    }

    private static async Task RebuildAsync(string connectionString, CancellationToken cancellationToken)
    {
        await DatabaseSchema.RevertAsync(connectionString, cancellationToken);
        await DatabaseSchema.MigrateAsync(connectionString, cancellationToken);
    }

    private static string DatabaseName(string connectionString) =>
        new SqlConnectionStringBuilder(connectionString).InitialCatalog;

    private static async Task<ScriptedOperator> AdministratorAsync(BootstrapHost host, string connectionString)
    {
        ScriptedOperator admin = new(DatabaseName(connectionString), () => host.LatestCode);
        Assert.Equal(BootstrapResult.Created, await host.RunAsync(admin));
        return admin;
    }

    private static ResetOperator Person(BootstrapHost host, string connectionString, string login) =>
        new(DatabaseName(connectionString), login, () => host.LatestCode);

    private static async Task<HttpClient> BrowserAsync(BootstrapHost host)
    {
        HttpClient browser = host.Api.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(browser);
        return browser;
    }

    private static async Task<HttpStatusCode> SignInAsync(HttpClient browser, string login, string password)
    {
        using HttpResponseMessage response = await browser.PostAsJsonAsync(
            "/api/auth/staff/sign-in",
            new { loginIdentifier = login, password, captchaResponse = "dev-captcha-pass" },
            Cancel);
        return response.StatusCode;
    }

    private static async Task<HttpStatusCode> SubmitCodeAsync(HttpClient browser, string code)
    {
        using HttpResponseMessage response = await browser.PostAsJsonAsync("/api/auth/staff/otp", new { code }, Cancel);
        return response.StatusCode;
    }

    /// <summary>The state five wrong passwords leave behind.</summary>
    private static async Task LockAsync(BootstrapHost host, string connectionString)
    {
        await using IamDbContext iam = IamDbContext.Create(connectionString);
        DateTimeOffset? until = host.Api.Clock.GetUtcNow() + TimeSpan.FromMinutes(15);
        Assert.Equal(1, await iam.StaffCredentials.ExecuteUpdateAsync(
            set => set.SetProperty(x => x.FailedSignInCount, 5).SetProperty(x => x.LockedUntil, until), Cancel));
    }

    private static async Task<StaffCredential> CredentialAsync(string connectionString)
    {
        await using IamDbContext iam = IamDbContext.Create(connectionString);
        return await iam.StaffCredentials.AsNoTracking().SingleAsync(Cancel);
    }

    /// <summary>Everything a reset may write, so that "changed nothing" can be compared.</summary>
    private static async Task<string> SnapshotAsync(string connectionString)
    {
        await using IamDbContext iam = IamDbContext.Create(connectionString);
        return JsonSerializer.Serialize(new
        {
            Accounts = await iam.Accounts.AsNoTracking().ToListAsync(Cancel),
            Credentials = await iam.StaffCredentials.AsNoTracking().ToListAsync(Cancel),
            Sessions = await iam.ReferenceSessions.AsNoTracking().OrderBy(x => x.SessionId).ToListAsync(Cancel),
            Audit = (await AuditAsync(connectionString)).Count,
        });
    }

    private static async Task<List<AuditEnvelope>> AuditAsync(string connectionString)
    {
        await using AudDbContext audit = AudDbContext.Create(connectionString);
        return await audit.AuditEnvelopes.IgnoreQueryFilters().AsNoTracking().ToListAsync(Cancel);
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(Cancel);
        await using SqlCommand command = new(sql, connection);
        Assert.NotEqual(0, await command.ExecuteNonQueryAsync(Cancel));
    }

    /// <summary>Writes the record for real and then fails.</summary>
    private sealed class FailingAudit(IAuditTrail inner) : IAuditTrail
    {
        internal const string Message = "synthetic-injected-failure-4b7d";

        public async Task AppendAsync(
            DbTransaction transaction, AuditEffect effect, CancellationToken cancellationToken)
        {
            await inner.AppendAsync(transaction, effect, cancellationToken);
            throw new InvalidOperationException(Message);
        }

        public Task RecordRefusalAsync(AuditRefusal refusal, CancellationToken cancellationToken) =>
            inner.RecordRefusalAsync(refusal, cancellationToken);
    }
}
