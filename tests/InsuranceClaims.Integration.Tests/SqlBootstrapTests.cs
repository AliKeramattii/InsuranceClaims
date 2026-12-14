using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using InsuranceClaims.Host.Bootstrap;
using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Aud.Writing;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The one-time bootstrap of the first brokerage administrator on the real database. The command runs
/// only on a database that never had one, and its audit records cannot be deleted, so every test
/// rebuilds the test database before and after.
/// </summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlBootstrapTests(SqlSchemaFixture schema) : IAsyncDisposable
{
    private static readonly string[] WrittenTables =
    [
        "Iam_Account", "Iam_StaffCredential", "Iam_PhoneCredential",
        "Org_Organization", "Org_BrokerageTenant", "Org_Membership", "Org_OrganizationRole",
        "Org_Permission", "Org_RolePermission", "Org_MembershipRoleGrant", "Aud_AuditEnvelope",
    ];

    private string? rebuilt;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Bootstrap_CreatesTheAdministrator_WithASeparateBrokerGrant_AndAnAuditRecordForEach()
    {
        string connectionString = await EmptyDatabaseAsync();
        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        ScriptedOperator person = Person(host, connectionString);

        BootstrapResult result = await host.RunAsync(person);

        Assert.Equal(BootstrapResult.Created, result);
        await using IamDbContext iam = IamDbContext.Create(connectionString);
        Account account = Assert.Single(await iam.Accounts.AsNoTracking().ToListAsync(Cancel));
        StaffCredential credential = Assert.Single(await iam.StaffCredentials.AsNoTracking().ToListAsync(Cancel));
        PhoneCredential phone = Assert.Single(await iam.PhoneCredentials.AsNoTracking().ToListAsync(Cancel));
        Assert.Equal("Active", account.AccountStatus);
        Assert.Equal(person.Login, credential.LoginIdentifierKey);
        Assert.Equal("Current", phone.BindingState);
        Assert.NotNull(phone.VerifiedAt);
        Assert.Equal(
            person.NormalizedPhone,
            host.Api.Services.GetRequiredService<PhoneProtector>()
                .Unprotect(phone.PhoneCredentialId, phone.ProtectedPhone));

        await using OrgDbContext org = OrgDbContext.Create(connectionString);
        Organization organization = Assert.Single(await org.Organizations.AsNoTracking().ToListAsync(Cancel));
        BrokerageTenant tenant = Assert.Single(await org.BrokerageTenants.AsNoTracking().ToListAsync(Cancel));
        Membership membership = Assert.Single(await org.Memberships.AsNoTracking().ToListAsync(Cancel));
        Assert.Equal(person.Brokerage, organization.DisplayName);
        Assert.Equal(account.AccountId, membership.AccountId);
        List<OrganizationRole> roles = await org.OrganizationRoles.AsNoTracking().ToListAsync(Cancel);
        Assert.Equal(
            [RoleTypes.Broker, RoleTypes.BrokerageAdmin],
            roles.Select(x => x.RoleTypeCode).Order(StringComparer.Ordinal));
        List<MembershipRoleGrant> grants = await org.MembershipRoleGrants.AsNoTracking().ToListAsync(Cancel);
        Assert.Equal(2, grants.Count);

        // Keep brokerage work separate from member and branding administration.
        Guid brokerRole = roles.Single(x => x.RoleTypeCode == RoleTypes.Broker).RoleId;
        List<Permission> permissions = await org.Permissions.ToListAsync(Cancel);
        ILookup<bool, string> operations = (await org.RolePermissions.ToListAsync(Cancel)).ToLookup(
            x => x.RoleId == brokerRole,
            x => permissions.Single(p => p.PermissionId == x.PermissionId).OperationCode);
        Assert.Equal(
            [
                "Assessment.Read", "Assessment.Resolve", "AssessmentOffer.Manage", "AssessmentOffer.Reassess",
                "Assignment.Reassess", "Assignment.Revoke",
                "Case.CorrectRegistration", "Case.CreateDraft", "Case.Read", "Case.ResolveDuplicate",
                "Case.UpdateDetails", "Case.UpdateDraft", "ClaimDraft.Manage", "ClaimDraft.Read",
                "DocumentRequest.Manage", "DocumentRequest.Read",
                "Report.Review",
            ],
            operations[true].Order(StringComparer.Ordinal));
        Assert.Equal(
            ["Brand.Manage", "Brand.Publish", "Brand.Read", "Member.Manage", "Member.Read", "Role.Assign",
                "TenantDomain.Manage", "TenantDomain.Read"],
            operations[false].Order(StringComparer.Ordinal));

        List<AuditEnvelope> audit = await AuditAsync(connectionString);
        Assert.Equal(
            ["Bootstrap.BrokerRoleGrant", "Bootstrap.FirstBrokerageAdmin", "Bootstrap.MemberAdministrationGrant"],
            audit.Select(x => x.ActionCode).Order(StringComparer.Ordinal));
        Assert.All(audit, x =>
        {
            Assert.Equal("A", x.EvidenceClass);
            Assert.Equal("SecurityAdministration", x.AuditKind);
            Assert.Null(x.ActorAccountId);
            Assert.Equal("BootstrapCommand", x.ServiceActor);
            Assert.Equal(tenant.TenantId, x.OwnerTenantId);
            Assert.Equal(organization.OrganizationId, x.ActingOrganizationId);
        });
        // Two records name the administrator grant: the grant itself and the rights its role got.
        Assert.Equal(
            grants.Select(x => x.RoleGrantId).Order(),
            audit.Select(x => x.ResourceId!.Value).Distinct().Order());
    }

    [Fact]
    public async Task SecondRun_IsRefused_BeforeAnythingIsAsked_AndChangesNothing()
    {
        string connectionString = await EmptyDatabaseAsync();
        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        Assert.Equal(BootstrapResult.Created, await host.RunAsync(Person(host, connectionString)));
        Dictionary<string, int> before = await CountsAsync(connectionString);
        ScriptedOperator again = Person(host, connectionString);

        BootstrapResult result = await host.RunAsync(again);

        Assert.Equal(BootstrapResult.Refused, result);
        Assert.Equal(["Type the database name to continue"], again.Asked);
        Assert.Equal(before, await CountsAsync(connectionString));
    }

    /// <summary>The audit record closes the command even after the grant itself is gone.</summary>
    [Theory]
    [InlineData("UPDATE dbo.Org_MembershipRoleGrant SET GrantState = 'Revoked';")]
    [InlineData("DELETE dbo.Org_MembershipRoleGrant;")]
    public async Task RunAfterTheGrantWasRevokedOrRemoved_IsStillRefused(string change)
    {
        string connectionString = await EmptyDatabaseAsync();
        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        Assert.Equal(BootstrapResult.Created, await host.RunAsync(Person(host, connectionString)));
        await ExecuteAsync(connectionString, change);

        Assert.Equal(BootstrapResult.Refused, await host.RunAsync(Person(host, connectionString)));
        Assert.Equal(1, (await CountsAsync(connectionString))["Iam_Account"]);
    }

    /// <summary>An administrator made any other way also closes the command, without any audit record.</summary>
    [Fact]
    public async Task AnExistingAdministrator_ClosesTheCommand()
    {
        string connectionString = await EmptyDatabaseAsync();
        await using TwoTenants existing = await TwoTenants.SeedAsync(connectionString);
        await existing.GrantRoleAsync(existing.A.Broker, RoleTypes.BrokerageAdmin);
        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        Dictionary<string, int> before = await CountsAsync(connectionString);

        BootstrapResult result = await host.RunAsync(Person(host, connectionString));

        Assert.Equal(BootstrapResult.Refused, result);
        Assert.Equal(before, await CountsAsync(connectionString));
    }

    [Fact]
    public async Task TwoRunsAtOnce_CreateExactlyOneAdministrator()
    {
        string connectionString = await EmptyDatabaseAsync();
        await using BootstrapHost first = await BootstrapHost.StartAsync(connectionString);
        await using BootstrapHost second = await BootstrapHost.StartAsync(connectionString);
        // Both pass the early check and receive a code before either writes anything.
        using Barrier bothHaveACode = new(2);
        ScriptedOperator Racing(BootstrapHost host) => new(DatabaseName(connectionString), () =>
        {
            Assert.True(bothHaveACode.SignalAndWait(TimeSpan.FromSeconds(60)));
            return host.LatestCode;
        });

        BootstrapResult[] results = await Task.WhenAll(
            Task.Run(() => first.RunAsync(Racing(first)), Cancel),
            Task.Run(() => second.RunAsync(Racing(second)), Cancel));

        Assert.Equal([BootstrapResult.Created, BootstrapResult.Refused], results.Order());
        Dictionary<string, int> counts = await CountsAsync(connectionString);
        Assert.Equal(1, counts["Iam_Account"]);
        Assert.Equal(1, counts["Org_Organization"]);
        Assert.Equal(2, counts["Org_MembershipRoleGrant"]);
        Assert.Equal(3, counts["Aud_AuditEnvelope"]);
    }

    /// <summary>The first two audit records come midway, the third after everything has been written.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task FailureAtAnyPoint_LeavesNothingBehind_AndTheCommandCanRunAgain(int failingAuditRecord)
    {
        string connectionString = await EmptyDatabaseAsync();
        await using (BootstrapHost broken = await BootstrapHost.StartAsync(
            connectionString,
            services => services.AddScoped<IAuditTrail>(provider => new FailingAudit(
                ActivatorUtilities.CreateInstance<AuditTrail>(provider), failingAuditRecord))))
        {
            ScriptedOperator person = Person(broken, connectionString);

            Assert.Equal(BootstrapResult.Failed, await broken.RunAsync(person));
            Assert.DoesNotContain(FailingAudit.Message, person.Output, StringComparison.Ordinal);
        }

        Assert.All(await CountsAsync(connectionString), table => Assert.Equal(0, table.Value));

        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        Assert.Equal(BootstrapResult.Created, await host.RunAsync(Person(host, connectionString)));
    }

    [Fact]
    public async Task WrongCode_FiveTimes_CreatesNothing()
    {
        string connectionString = await EmptyDatabaseAsync();
        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        ScriptedOperator person = new(
            DatabaseName(connectionString), () => host.LatestCode == "000000" ? "000001" : "000000");

        BootstrapResult result = await host.RunAsync(person);

        Assert.Equal(BootstrapResult.Cancelled, result);
        Assert.Equal(PendingEnrollment.MaxAttempts, person.Asked.Count(x => x == "Code"));
        Assert.All(await CountsAsync(connectionString), table => Assert.Equal(0, table.Value));
    }

    [Fact]
    public async Task PasswordAndPhone_AppearInNoOutputNoLogNoAuditRecord_AndNowhereInClear()
    {
        string connectionString = await EmptyDatabaseAsync();
        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        ScriptedOperator person = Person(host, connectionString);

        Assert.Equal(BootstrapResult.Created, await host.RunAsync(person));

        string audit = JsonSerializer.Serialize(await AuditAsync(connectionString));
        foreach (string written in (string[])[person.Output, host.DevOutput, host.Api.Logs.All, audit])
        {
            Assert.DoesNotContain(person.Password, written, StringComparison.Ordinal);
            Assert.DoesNotContain(person.Phone, written, StringComparison.Ordinal);
            Assert.DoesNotContain(person.NormalizedPhone[3..], written, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(person.Login, person.Output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(person.Login, host.Api.Logs.All, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(person.Login, audit, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(person.Brokerage, audit, StringComparison.Ordinal);
        // The Dev provider's own line is the only place the code is written.
        Assert.DoesNotContain(host.LatestCode, person.Output, StringComparison.Ordinal);
        Assert.DoesNotContain($"code: {host.LatestCode}", host.Api.Logs.All, StringComparison.Ordinal);

        await using IamDbContext iam = IamDbContext.Create(connectionString);
        StaffCredential credential = await iam.StaffCredentials.AsNoTracking().SingleAsync(Cancel);
        PhoneCredential phone = await iam.PhoneCredentials.AsNoTracking().SingleAsync(Cancel);
        Assert.DoesNotContain(person.Password, credential.PasswordVerifier, StringComparison.Ordinal);
        Assert.DoesNotContain(
            person.NormalizedPhone[3..], Encoding.Latin1.GetString(phone.ProtectedPhone), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AfterwardsTheAdministratorSignsInOverHttps_WithTheDevProviders_AndWorksWithCases()
    {
        string connectionString = await EmptyDatabaseAsync();
        await using BootstrapHost host = await BootstrapHost.StartAsync(connectionString);
        ScriptedOperator person = Person(host, connectionString);
        Assert.Equal(BootstrapResult.Created, await host.RunAsync(person));
        using HttpClient browser = host.Api.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(browser);

        using HttpResponseMessage badCaptcha = await browser.PostAsJsonAsync(
            "/api/auth/staff/sign-in",
            new { loginIdentifier = person.Login, password = person.Password, captchaResponse = "wrong" }, Cancel);
        using HttpResponseMessage started = await browser.PostAsJsonAsync(
            "/api/auth/staff/sign-in",
            new { loginIdentifier = person.Login, password = person.Password, captchaResponse = "dev-captcha-pass" },
            Cancel);

        await AssertProblemAsync(badCaptcha, HttpStatusCode.BadRequest, "captcha_rejected");
        // An administrator needs the second factor: the password alone starts no session.
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);

        using HttpResponseMessage completed = await browser.PostAsJsonAsync(
            "/api/auth/staff/otp", new { code = host.LatestCode }, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
        await ApiTestHost.AddCsrfTokenAsync(browser);

        using HttpResponseMessage list = await browser.GetAsync("/api/cases", Cancel);
        using HttpResponseMessage created = await browser.PostWithKeyAsync(
            "/api/cases", new { manualAddress = "Synthetic address" }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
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

    private static ScriptedOperator Person(BootstrapHost host, string connectionString) =>
        new(DatabaseName(connectionString), () => host.LatestCode);

    private static async Task<List<AuditEnvelope>> AuditAsync(string connectionString)
    {
        await using AudDbContext audit = AudDbContext.Create(connectionString);
        return await audit.AuditEnvelopes.IgnoreQueryFilters().AsNoTracking().ToListAsync(Cancel);
    }

    private static async Task<Dictionary<string, int>> CountsAsync(string connectionString)
    {
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(Cancel);
        Dictionary<string, int> counts = [];
        foreach (string table in WrittenTables)
        {
            await using SqlCommand command = new($"SELECT COUNT(*) FROM dbo.{table};", connection);
            counts[table] = (int)(await command.ExecuteScalarAsync(Cancel))!;
        }

        return counts;
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(Cancel);
        await using SqlCommand command = new(sql, connection);
        Assert.NotEqual(0, await command.ExecuteNonQueryAsync(Cancel));
    }

    /// <summary>Writes the record for real and then fails, the n-th time it is asked.</summary>
    private sealed class FailingAudit(IAuditTrail inner, int failingRecord) : IAuditTrail
    {
        internal const string Message = "synthetic-injected-failure-9c1e";

        private int written;

        public async Task AppendAsync(
            DbTransaction transaction, AuditEffect effect, CancellationToken cancellationToken)
        {
            await inner.AppendAsync(transaction, effect, cancellationToken);
            if (++written == failingRecord)
            {
                throw new InvalidOperationException(Message);
            }
        }

        public Task RecordRefusalAsync(AuditRefusal refusal, CancellationToken cancellationToken) =>
            inner.RecordRefusalAsync(refusal, cancellationToken);
    }
}
