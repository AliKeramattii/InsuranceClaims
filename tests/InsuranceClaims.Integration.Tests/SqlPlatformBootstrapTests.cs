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
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The one-time creation of the platform administrator on the real database, in the Production
/// environment with a stand-in SMS provider. Each test rebuilds the test database before and after.
/// </summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlPlatformBootstrapTests(SqlSchemaFixture schema) : IAsyncDisposable
{
    private const string Operator = PlatformBootstrapGateTests.Operator;

    private string? rebuilt;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Created_WithItsReferencesAndAudit_AndSignsInOnlyWithTheCode()
    {
        string connection = await EmptyDatabaseAsync();
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        Person person = new(host, connection);

        Assert.Equal(BootstrapResult.Created, await RunAsync(host, person.Console));

        await using IamDbContext iam = IamDbContext.Create(connection);
        PlatformRoleGrant grant = Assert.Single(await iam.PlatformRoleGrants.AsNoTracking().ToListAsync(Cancel));
        Account account = Assert.Single(await iam.Accounts.AsNoTracking().ToListAsync(Cancel));
        Assert.Equal(account.AccountId, grant.AccountId);
        Assert.Equal("Active", grant.GrantState);
        Assert.Equal(
            person.References,
            new PlatformAuthorityReferences(grant.AuthorityDecisionId, grant.OwnerApprovalEvidenceId, grant.IdentityEvidenceId));
        AuditEnvelope record = Assert.Single(await AuditAsync(connection));
        Assert.Equal("Bootstrap.PlatformSuperAdmin", record.ActionCode);
        Assert.Equal("A", record.EvidenceClass);
        Assert.Equal(Operator, record.ServiceActor);
        Assert.Equal(grant.PlatformGrantId, record.ResourceId);

        string code = host.Codes.Latest;
        foreach (string written in (string[])[person.Console.Output, host.Logs.All, JsonSerializer.Serialize(record)])
        {
            Assert.DoesNotContain(person.Password, written, StringComparison.Ordinal);
            Assert.DoesNotContain(person.Phone[1..], written, StringComparison.Ordinal);
            Assert.DoesNotContain(person.Login, written, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(code, person.Console.Output, StringComparison.Ordinal);

        using HttpClient browser = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(browser);
        using HttpResponseMessage started = await browser.PostAsJsonAsync("/api/auth/staff/sign-in", new
        {
            loginIdentifier = person.Login, password = person.Password, captchaResponse = ApiTestHost.SyntheticCaptcha, platform = true,
        }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        using HttpResponseMessage early = await browser.GetAsync("/api/platform/organizations", Cancel);
        await AssertProblemAsync(early, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage completed = await browser.PostAsJsonAsync(
            "/api/auth/staff/otp", new { code = host.Codes.Latest }, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
        using HttpResponseMessage organizations = await browser.GetAsync("/api/platform/organizations", Cancel);
        Assert.Equal(HttpStatusCode.OK, organizations.StatusCode);
    }

    [Fact]
    public async Task AnotherCode_NeedsTheGrantToStillStand()
    {
        string connection = await EmptyDatabaseAsync();
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        Person person = new(host, connection);
        Assert.Equal(BootstrapResult.Created, await RunAsync(host, person.Console));
        using HttpClient browser = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(browser);
        using HttpResponseMessage started = await browser.PostAsJsonAsync("/api/auth/staff/sign-in", new
        {
            loginIdentifier = person.Login, password = person.Password, captchaResponse = ApiTestHost.SyntheticCaptcha, platform = true,
        }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        host.Clock.Advance(TimeSpan.FromSeconds(61));

        using HttpResponseMessage resent = await browser.PostAsync("/api/auth/staff/resend", null, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, resent.StatusCode);
        int codes = host.Codes.Count;
        await ExecuteAsync(connection, "UPDATE dbo.Iam_PlatformRoleGrant SET GrantState = 'Revoked';");
        host.Clock.Advance(TimeSpan.FromSeconds(61));
        using HttpResponseMessage refused = await browser.PostAsync("/api/auth/staff/resend", null, Cancel);

        await AssertProblemAsync(refused, HttpStatusCode.Unauthorized, "password_required");
        Assert.Equal(codes, host.Codes.Count);
    }

    /// <summary>The second run also stays refused when the grant is gone: the audit record cannot be deleted.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("UPDATE dbo.Iam_PlatformRoleGrant SET GrantState = 'Revoked';")]
    [InlineData("DELETE dbo.Iam_PlatformRoleGrant;")]
    public async Task ASecondRun_IsRefused_BeforeAnySecretIsAsked_AndChangesNothing(string? change)
    {
        string connection = await EmptyDatabaseAsync();
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        Assert.Equal(BootstrapResult.Created, await RunAsync(host, new Person(host, connection).Console));
        if (change is not null)
        {
            await ExecuteAsync(connection, change);
        }

        string before = await SnapshotAsync(connection);
        int codes = host.Codes.Count;
        Person again = new(host, connection);

        Assert.Equal(BootstrapResult.Refused, await RunAsync(host, again.Console));
        Assert.Equal(["Type the database name to continue"], again.Console.Asked);
        Assert.Equal(codes, host.Codes.Count);
        Assert.Equal(before, await SnapshotAsync(connection));
    }

    [Fact]
    public async Task TwoRunsAtOnce_CreateExactlyOne()
    {
        string connection = await EmptyDatabaseAsync();
        await using ApiTestHost first = await ApiTestHost.StartAsync(connection);
        await using ApiTestHost second = await ApiTestHost.StartAsync(connection);
        using Barrier bothHaveACode = new(2);
        ScriptedConsole Racing(ApiTestHost host) => new Person(host, connection, () =>
        {
            Assert.True(bothHaveACode.SignalAndWait(TimeSpan.FromSeconds(60)));
            return host.Codes.Latest;
        }).Console;

        BootstrapResult[] results = await Task.WhenAll(
            Task.Run(() => RunAsync(first, Racing(first)), Cancel), Task.Run(() => RunAsync(second, Racing(second)), Cancel));

        Assert.Equal([BootstrapResult.Created, BootstrapResult.Refused], results.Order());
        await using IamDbContext iam = IamDbContext.Create(connection);
        Assert.Equal(1, await iam.Accounts.CountAsync(Cancel));
        Assert.Equal(1, await iam.PlatformRoleGrants.CountAsync(Cancel));
    }

    [Theory]
    [InlineData("Authority decision reference (UUID)", "")]
    [InlineData("Owner approval reference (UUID)", "approved by phone")]
    [InlineData("Identity evidence reference (UUID)", "00000000-0000-0000-0000-000000000000")]
    [InlineData("Password", "Elevenchars")]
    [InlineData("Password again", "Synthetic-something-else")]
    [InlineData("Mobile number", "12")]
    [InlineData("Code", "wrong")]
    public async Task AnAnswerThatIsNotAcceptable_CreatesNothing(string prompt, string answer)
    {
        string connection = await EmptyDatabaseAsync();
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        Person person = prompt == "Code"
            ? new Person(host, connection, () => host.Codes.Latest == "000000" ? "000001" : "000000")
            : new Person(host, connection, change: (prompt, answer));

        Assert.Equal(BootstrapResult.Cancelled, await RunAsync(host, person.Console));
        Assert.Equal(prompt == "Code" ? 1 : 0, host.Codes.Count);
        Assert.Equal(0, await RowsAsync(connection));
    }

    [Fact]
    public async Task AFailedAuditRecord_LeavesNothingBehind_AndTheCommandCanRunAgain()
    {
        string connection = await EmptyDatabaseAsync();
        await using (ApiTestHost broken = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            WithProviders = true,
            ConfigureServices = services => services.AddScoped<IAuditTrail>(
                provider => new FailingAudit(ActivatorUtilities.CreateInstance<AuditTrail>(provider))),
        }))
        {
            Person person = new(broken, connection);
            Assert.Equal(BootstrapResult.Failed, await RunAsync(broken, person.Console));
            Assert.DoesNotContain(FailingAudit.Message, person.Console.Output, StringComparison.Ordinal);
            Assert.Equal(0, await RowsAsync(connection));
        }

        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        Assert.Equal(BootstrapResult.Created, await RunAsync(host, new Person(host, connection).Console));
    }

    /// <summary>ADR-083: the last administrator is recovered only with the owner's approval, which is audited.</summary>
    [Fact]
    public async Task ResettingThePlatformAdministrator_NeedsTheOwnersApproval()
    {
        string connection = await EmptyDatabaseAsync();
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        Person person = new(host, connection);
        Assert.Equal(BootstrapResult.Created, await RunAsync(host, person.Console));
        string database = new SqlConnectionStringBuilder(connection).InitialCatalog;
        string before = await SnapshotAsync(connection);

        ResetOperator without = new(database, person.Login, () => host.Codes.Latest) { Approval = "none" };
        Assert.Equal(PasswordResetResult.Cancelled, await ResetOperator.RunAsync(host, without, Operator));
        Assert.Equal(before, await SnapshotAsync(connection));

        Guid approval = Guid.NewGuid();
        ResetOperator with = new(database, person.Login, () => host.Codes.Latest) { Approval = approval.ToString() };
        Assert.Equal(PasswordResetResult.Reset, await ResetOperator.RunAsync(host, with, Operator));
        AuditEnvelope reset = Assert.Single(await AuditAsync(connection), x => x.ActionCode == "Staff.ResetPassword");
        Assert.Equal(Operator, reset.ServiceActor);
        Assert.Equal(approval.ToString("N"), reset.OutcomeCode);
    }

    public async ValueTask DisposeAsync()
    {
        if (rebuilt is not null)
        {
            await RebuildAsync(rebuilt, CancellationToken.None);
        }
    }

    private static async Task<BootstrapResult> RunAsync(ApiTestHost host, ScriptedConsole console)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        return await ActivatorUtilities.CreateInstance<PlatformAdminBootstrap>(scope.ServiceProvider)
            .RunAsync(console, Operator, Cancel);
    }

    private async Task<string> EmptyDatabaseAsync()
    {
        rebuilt = schema.RequireConnectionString();
        await RebuildAsync(rebuilt, Cancel);
        return rebuilt;
    }

    private static async Task RebuildAsync(string connection, CancellationToken cancellationToken)
    {
        await DatabaseSchema.RevertAsync(connection, cancellationToken);
        await DatabaseSchema.MigrateAsync(connection, cancellationToken);
    }

    private static async Task<List<AuditEnvelope>> AuditAsync(string connection)
    {
        await using AudDbContext audit = AudDbContext.Create(connection);
        return await audit.AuditEnvelopes.IgnoreQueryFilters().AsNoTracking().ToListAsync(Cancel);
    }

    private static async Task<int> RowsAsync(string connection)
    {
        await using IamDbContext iam = IamDbContext.Create(connection);
        return await iam.Accounts.CountAsync(Cancel) + await iam.StaffCredentials.CountAsync(Cancel)
            + await iam.PhoneCredentials.CountAsync(Cancel) + await iam.PlatformRoleGrants.CountAsync(Cancel)
            + (await AuditAsync(connection)).Count;
    }

    private static async Task<string> SnapshotAsync(string connection)
    {
        await using IamDbContext iam = IamDbContext.Create(connection);
        return JsonSerializer.Serialize(new
        {
            Accounts = await iam.Accounts.AsNoTracking().ToListAsync(Cancel),
            Credentials = await iam.StaffCredentials.AsNoTracking().ToListAsync(Cancel),
            Grants = await iam.PlatformRoleGrants.AsNoTracking().ToListAsync(Cancel),
            Audit = (await AuditAsync(connection)).Count,
        });
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(Cancel);
        await using SqlCommand command = new(sql, connection);
        Assert.NotEqual(0, await command.ExecuteNonQueryAsync(Cancel));
    }

    /// <summary>The answers of one person; the references are synthetic.</summary>
    private sealed class Person
    {
        internal Person(ApiTestHost host, string connection, Func<string>? code = null, (string Prompt, string Answer)? change = null)
        {
            Dictionary<string, string> answers = new()
            {
                ["Type the database name to continue"] = new SqlConnectionStringBuilder(connection).InitialCatalog,
                ["Authority decision reference (UUID)"] = References.AuthorityDecisionId.ToString(),
                ["Owner approval reference (UUID)"] = References.OwnerApprovalEvidenceId.ToString(),
                ["Identity evidence reference (UUID)"] = References.IdentityEvidenceId.ToString(),
                ["Platform administrator login (for example an email address)"] = Login,
                ["Password"] = Password,
                ["Password again"] = Password,
                ["Mobile number"] = Phone,
            };
            if (change is { } other)
            {
                answers[other.Prompt] = other.Answer;
            }

            Console = new ScriptedConsole(answers) { Code = code ?? (() => host.Codes.Latest) };
        }

        internal PlatformAuthorityReferences References { get; } = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        internal string Login { get; } = $"platform-{Guid.NewGuid():N}@example.invalid";

        internal string Password { get; } = $"Synthetic-{Guid.NewGuid():N}";

        internal string Phone { get; } = $"0900{Random.Shared.Next(1_000_000, 9_999_999)}";

        internal ScriptedConsole Console { get; }
    }

    /// <summary>Writes the record for real and then fails.</summary>
    private sealed class FailingAudit(IAuditTrail inner) : IAuditTrail
    {
        internal const string Message = "synthetic-injected-failure-7e2a";

        public async Task AppendAsync(DbTransaction transaction, AuditEffect effect, CancellationToken cancellationToken)
        {
            await inner.AppendAsync(transaction, effect, cancellationToken);
            throw new InvalidOperationException(Message);
        }

        public Task RecordRefusalAsync(AuditRefusal refusal, CancellationToken cancellationToken) =>
            inner.RecordRefusalAsync(refusal, cancellationToken);
    }
}
