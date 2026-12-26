using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// An administrator creates a staff account or resets its password over HTTP on the real database, and
/// the member of staff replaces the temporary password. The host runs in the Production environment.
/// </summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlStaffProvisioningTests(SqlSchemaFixture schema)
{
    private const string Members = "/api/members";
    private const string Accounts = "/api/members/accounts";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ANewAccount_ReplacesItsTemporaryPassword_WithTheCode_AndThenSignsIn()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        NewStaff staff = NewStaff.Create();

        using HttpResponseMessage created = await CreateAsync(admin, staff, RoleTypes.Operator);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.True(created.Headers.CacheControl?.NoStore);
        JsonElement body = await ReadBodyAsync(created);
        string temporary = body.GetProperty("temporaryPassword").GetString()!;
        JsonElement member = body.GetProperty("member");
        Assert.Equal(staff.Login, member.GetProperty("loginIdentifier").GetString());
        Assert.Equal($"{Members}/{member.GetProperty("membershipId").GetGuid()}", created.Headers.Location!.OriginalString);
        Assert.Equal(0, s.Host.Codes.Count);
        Guid accountId = await s.AccountOfAsync(staff.Login);

        using HttpClient browser = await s.BrowserAsync();
        using (HttpResponseMessage started = await SignInAsync(browser, staff.Login, temporary))
        {
            Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
            Assert.True((await ReadBodyAsync(started)).GetProperty("passwordChangeRequired").GetBoolean());
        }

        string code = s.Host.Codes.Latest;
        // The code of this step opens no session, neither by itself nor at the ordinary code step.
        await RefusedAsync(browser, "/api/auth/staff/otp", new { code }, HttpStatusCode.Unauthorized, "otp_rejected");
        using (HttpResponseMessage none = await browser.GetAsync("/api/auth/session", Cancel))
        {
            await AssertProblemAsync(none, HttpStatusCode.Unauthorized, "authentication_required");
        }

        await RefusedAsync(browser, "/api/auth/staff/password", new { code, newPassword = "Elevenchars" }, HttpStatusCode.BadRequest, "invalid_request");
        await RefusedAsync(browser, "/api/auth/staff/password", new { code, newPassword = temporary }, HttpStatusCode.BadRequest, "password_unchanged");
        await RefusedAsync(browser, "/api/auth/staff/password", new { code = Other(code), newPassword = staff.Password }, HttpStatusCode.Unauthorized, "otp_rejected");
        using (HttpClient elsewhere = await s.BrowserAsync())
        {
            await RefusedAsync(elsewhere, "/api/auth/staff/password", new { code, newPassword = staff.Password }, HttpStatusCode.Unauthorized, "otp_rejected");
        }

        using (HttpResponseMessage changed = await browser.PostAsJsonAsync(
            "/api/auth/staff/password", new { code, newPassword = staff.Password }, Cancel))
        {
            Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
            Assert.DoesNotContain(changed.Headers.GetValues("Set-Cookie"), x => x.StartsWith("__Host-ic_session", StringComparison.Ordinal));
        }

        using HttpClient fresh = await s.BrowserAsync();
        await RefusedAsync(fresh, "/api/auth/staff/password", new { code, newPassword = staff.Password + "2" }, HttpStatusCode.Unauthorized, "otp_rejected");
        using (HttpResponseMessage old = await SignInAsync(fresh, staff.Login, temporary))
        {
            await AssertProblemAsync(old, HttpStatusCode.Unauthorized, "invalid_credentials");
        }

        // An operator without sensitive rights needs no second factor afterwards (ADR-087).
        using (HttpResponseMessage own = await SignInAsync(fresh, staff.Login, staff.Password))
        {
            Assert.Equal(HttpStatusCode.NoContent, own.StatusCode);
        }

        using (HttpResponseMessage cases = await fresh.GetAsync("/api/cases", Cancel))
        {
            Assert.Equal(HttpStatusCode.OK, cases.StatusCode);
        }

        await using IamDbContext iam = IamDbContext.Create(s.ConnectionString);
        StaffCredential credential = await iam.StaffCredentials.AsNoTracking().SingleAsync(x => x.AccountId == accountId, Cancel);
        Assert.Null(credential.TemporaryPasswordExpiresAt);
        Assert.NotNull((await iam.PhoneCredentials.AsNoTracking().SingleAsync(x => x.AccountId == accountId, Cancel)).VerifiedAt);

        List<AuditEnvelope> audit = await s.AuditAsync();
        AuditEnvelope creation = Assert.Single(audit, x => x.ActionCode == "Member.CreateAccount" && x.ResourceId == accountId);
        Assert.Equal(s.Data.A.Broker.AccountId, creation.ActorAccountId);
        Assert.Equal(s.Data.A.Broker.TenantId, creation.OwnerTenantId);
        Assert.Equal("PhoneVerified", Assert.Single(
            audit, x => x.ActionCode == "Staff.ReplaceTemporaryPassword" && x.EvidenceClass == "A" && x.ResourceId == accountId).OutcomeCode);
        foreach (string written in (string[])[JsonSerializer.Serialize(audit), s.Host.Logs.All])
        {
            foreach (string secret in (string[])[temporary, staff.Password, staff.Phone, staff.Phone[1..]])
            {
                Assert.DoesNotContain(secret, written, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public async Task RepeatingTheRequest_CreatesOnce_AndNeverShowsThePasswordAgain()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        NewStaff staff = NewStaff.Create();
        string key = Guid.NewGuid().ToString();
        object Request(string mobile) => new { loginIdentifier = staff.Login, mobile, roles = new[] { RoleTypes.Broker } };

        using HttpResponseMessage first = await admin.PostWithKeyAsync(Accounts, Request(staff.Phone), key);
        using HttpResponseMessage again = await admin.PostWithKeyAsync(Accounts, Request(staff.Phone), key);
        using HttpResponseMessage other = await admin.PostWithKeyAsync(Accounts, Request(NewStaff.Create().Phone), key);
        using HttpResponseMessage taken = await CreateAsync(admin, staff with { Login = staff.Login.ToUpperInvariant() }, RoleTypes.Broker);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        Assert.Equal("true", Assert.Single(again.Headers.GetValues("Idempotency-Replayed")));
        JsonElement replay = await ReadBodyAsync(again);
        Assert.Equal(JsonValueKind.Null, replay.GetProperty("temporaryPassword").ValueKind);
        Assert.Equal(
            (await ReadBodyAsync(first)).GetProperty("member").GetProperty("membershipId").GetGuid(),
            replay.GetProperty("member").GetProperty("membershipId").GetGuid());
        await AssertProblemAsync(other, HttpStatusCode.Conflict, "idempotency_conflict");
        await AssertProblemAsync(taken, HttpStatusCode.Conflict, "account_not_available");
        await s.AccountOfAsync(staff.Login);
    }

    [Theory]
    [InlineData("synthetic@example.invalid", "09001234567", "BrokerageAdmin")]
    [InlineData("synthetic@example.invalid", "09001234567", "PlatformSuperAdmin")]
    [InlineData("synthetic@example.invalid", "09001234567", "InsuranceClaimsOperator")]
    [InlineData("synthetic@example.invalid", "09001234567", null)]
    [InlineData("synthetic@example.invalid", "123", "Broker")]
    [InlineData("two words", "09001234567", "Broker")]
    public async Task ARoleThatIsNotTheAdministratorsToGive_OrAnInvalidField_Is400(string login, string mobile, string? role)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);

        using HttpResponseMessage response = await admin.PostWithKeyAsync(
            Accounts, new { loginIdentifier = login, mobile, roles = role is null ? [] : new[] { role } }, Guid.NewGuid().ToString());

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_request");
        await using IamDbContext iam = IamDbContext.Create(s.ConnectionString);
        Assert.False(await iam.StaffCredentials.AnyAsync(x => x.LoginIdentifierKey == login, Cancel));
    }

    /// <summary>Otherwise an administrator could receive the code and hold a second identity with case rights.</summary>
    [Fact]
    public async Task TheAdministratorsOwnMobile_IsRefused()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        NewStaff staff = NewStaff.Create() with { Phone = "0" + s.AdministratorPhone[3..] };

        using HttpResponseMessage response = await CreateAsync(admin, staff, RoleTypes.Broker);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "account_not_available");
        await using IamDbContext iam = IamDbContext.Create(s.ConnectionString);
        Assert.False(await iam.StaffCredentials.AnyAsync(x => x.LoginIdentifierKey == staff.Login, Cancel));
    }

    [Fact]
    public async Task WithoutTheRight_TheSecondFactor_OrTheCsrfToken_NothingIsCreatedOrReset()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        (NewStaff staff, Guid membershipId, _) = await s.CreatedAsync(admin);
        string version = await ETagAsync(admin, membershipId);
        string reset = $"{Members}/{membershipId}/password-reset";
        Broker other = s.Data.B.Broker;
        using HttpClient broker = await s.Host.SignedInAsync(other.AccountId, other.MembershipId, other.OrganizationId);
        using HttpClient passwordOnly = await s.Host.SignedInAsync(
            s.Data.A.Broker.AccountId, s.Data.A.Broker.MembershipId, s.Data.A.Broker.OrganizationId, AuthLevels.Password);
        using HttpClient anonymous = await s.BrowserAsync();

        foreach ((HttpClient client, HttpStatusCode status, string code) in new[]
        {
            (broker, HttpStatusCode.Forbidden, "permission_denied"),
            (passwordOnly, HttpStatusCode.Forbidden, "mfa_required"),
            (anonymous, HttpStatusCode.Unauthorized, "authentication_required"),
        })
        {
            NewStaff refused = NewStaff.Create();
            using HttpResponseMessage create = await CreateAsync(client, refused, RoleTypes.Broker);
            using HttpResponseMessage change = await client.PostIfMatchAsync(reset, version);
            await AssertProblemAsync(create, status, code);
            await AssertProblemAsync(change, status, code);
            await using IamDbContext iam = IamDbContext.Create(s.ConnectionString);
            Assert.False(await iam.StaffCredentials.AnyAsync(x => x.LoginIdentifierKey == refused.Login, Cancel));
        }

        // Managing members is not enough to create one, which also gives roles.
        await s.Data.GrantRoleAsync(other, RoleTypes.BrokerageAdmin, TenantOperations.ManageMembers);
        using HttpResponseMessage partial = await CreateAsync(broker, NewStaff.Create(), RoleTypes.Broker);
        await AssertProblemAsync(partial, HttpStatusCode.Forbidden, "permission_denied");

        admin.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using HttpResponseMessage forgedCreate = await CreateAsync(admin, NewStaff.Create(), RoleTypes.Broker);
        using HttpResponseMessage forgedReset = await admin.PostIfMatchAsync(reset, version);
        await AssertProblemAsync(forgedCreate, HttpStatusCode.BadRequest, "antiforgery_rejected");
        await AssertProblemAsync(forgedReset, HttpStatusCode.BadRequest, "antiforgery_rejected");
        Assert.NotNull(staff);
    }

    [Fact]
    public async Task AnotherBrokeragesAdministrator_CannotReset_AndLearnsNothing()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient asA = await s.AdministratorAsync(s.Data.A);
        using HttpClient asB = await s.AdministratorAsync(s.Data.B);
        (NewStaff staff, Guid membershipId, _) = await s.CreatedAsync(asA);
        string version = await ETagAsync(asA, membershipId);
        string before = await s.CredentialAsync(staff.Login);

        using HttpResponseMessage foreign = await s.ResetAsync(asB, membershipId, version);

        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "member_not_found");
        Assert.Equal(before, await s.CredentialAsync(staff.Login));
    }

    [Fact]
    public async Task AReset_NeedsAFreshCode_EndsEverySession_AndGivesTheAdministratorNoWayIn()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        (NewStaff staff, Guid membershipId, string first) = await s.CreatedAsync(admin);
        Guid accountId = await s.AccountOfAsync(staff.Login);
        await s.ActivateAsync(staff, first);
        using HttpClient session = await s.Host.SignedInAsync(accountId, membershipId, s.Data.A.Broker.OrganizationId);
        using HttpClient second = await s.Host.SignedInAsync(accountId, membershipId, s.Data.A.Broker.OrganizationId);
        string version = await ETagAsync(admin, membershipId);
        string reset = $"{Members}/{membershipId}/password-reset";

        using HttpResponseMessage unversioned = await admin.PostAsJsonAsync(reset, new { }, Cancel);
        using HttpResponseMessage unproved = await admin.PostIfMatchAsync(reset, version);
        await AssertProblemAsync(unversioned, HttpStatusCode.PreconditionRequired, "precondition_required");
        await AssertProblemAsync(unproved, HttpStatusCode.Forbidden, "fresh_mfa_required");
        using (HttpResponseMessage still = await session.GetAsync("/api/auth/session", Cancel))
        {
            Assert.Equal(HttpStatusCode.OK, still.StatusCode);
        }

        using HttpResponseMessage done = await s.ResetAsync(admin, membershipId, version);
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        Assert.True(done.Headers.CacheControl?.NoStore);
        string temporary = (await ReadBodyAsync(done)).GetProperty("temporaryPassword").GetString()!;
        Assert.NotEqual(first, temporary);
        foreach (HttpClient ended in new[] { session, second })
        {
            using HttpResponseMessage refused = await ended.GetAsync("/api/auth/session", Cancel);
            await AssertProblemAsync(refused, HttpStatusCode.Unauthorized, "authentication_required");
        }

        // The code just used does not reset again.
        using (HttpRequestMessage replayed = new(HttpMethod.Post, reset) { Content = JsonContent.Create(new { }) })
        {
            replayed.Headers.TryAddWithoutValidation("If-Match", version);
            replayed.Headers.Add("X-Fresh-MFA-Code", s.Host.Codes.Latest);
            using HttpResponseMessage again = await admin.SendAsync(replayed, Cancel);
            await AssertProblemAsync(again, HttpStatusCode.Forbidden, "fresh_mfa_required");
        }

        // Knowing the temporary password only makes a code go to the member's own phone.
        using HttpClient browser = await s.BrowserAsync();
        using (HttpResponseMessage old = await SignInAsync(browser, staff.Login, staff.Password))
        {
            await AssertProblemAsync(old, HttpStatusCode.Unauthorized, "invalid_credentials");
        }

        using (HttpResponseMessage started = await SignInAsync(browser, staff.Login, temporary))
        {
            Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        }

        await using IamDbContext iam = IamDbContext.Create(s.ConnectionString);
        PhoneCredential phone = await iam.PhoneCredentials.AsNoTracking().SingleAsync(x => x.AccountId == accountId, Cancel);
        Assert.Equal(
            "+98" + staff.Phone[1..],
            s.Host.Services.GetRequiredService<PhoneProtector>().Unprotect(phone.PhoneCredentialId, phone.ProtectedPhone));
        List<ReferenceSession> sessions = await iam.ReferenceSessions.AsNoTracking().Where(x => x.AccountId == accountId).ToListAsync(Cancel);
        Assert.All(sessions, x => Assert.Equal("Revoked", x.SessionState));
        AuditEnvelope record = Assert.Single(await s.AuditAsync(), x => x.ActionCode == "Member.ResetPassword" && x.ResourceId == accountId);
        Assert.Equal(s.Data.A.Broker.AccountId, record.ActorAccountId);
        Assert.Equal("A", record.EvidenceClass);
    }

    [Fact]
    public async Task ASharedAccount_APlatformAdministrator_AnAdministrator_AndOneself_AreNotTheAdministratorsToReset()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        using HttpClient adminB = await s.AdministratorAsync(s.Data.B);
        (NewStaff shared, Guid sharedId, _) = await s.CreatedAsync(admin);
        (NewStaff platform, Guid platformId, _) = await s.CreatedAsync(admin);
        (_, Guid administratorId, _) = await s.CreatedAsync(admin);
        using (HttpResponseMessage joined = await adminB.PostWithKeyAsync(
            Members, new { loginIdentifier = shared.Login, roles = new[] { RoleTypes.Broker } }, Guid.NewGuid().ToString()))
        {
            Assert.Equal(HttpStatusCode.Created, joined.StatusCode);
        }

        await s.GrantPlatformRoleAsync(await s.AccountOfAsync(platform.Login));
        await s.Data.GrantRoleAsync(s.Data.A.Broker with { MembershipId = administratorId }, RoleTypes.BrokerageAdmin);

        foreach ((Guid id, HttpStatusCode status, string code) in new[]
        {
            (sharedId, HttpStatusCode.Conflict, "password_reset_not_available"),
            (platformId, HttpStatusCode.Conflict, "password_reset_not_available"),
            (administratorId, HttpStatusCode.Conflict, "administrator_change_not_supported"),
            (s.Data.A.Broker.MembershipId, HttpStatusCode.Forbidden, "own_membership_change_refused"),
        })
        {
            using HttpResponseMessage refused = await s.ResetAsync(admin, id, await ETagAsync(admin, id));
            await AssertProblemAsync(refused, status, code);
            s.Host.Clock.Advance(TimeSpan.FromSeconds(61));
        }

        using HttpResponseMessage detail = await admin.GetAsync($"{Members}/{sharedId}", Cancel);
        Assert.False((await ReadBodyAsync(detail)).GetProperty("actions").GetProperty("canResetPassword").GetBoolean());
        Assert.DoesNotContain(await s.AuditAsync(), x => x.ActionCode == "Member.ResetPassword" && x.EvidenceClass == "A"
            && x.ActorAccountId == s.Data.A.Broker.AccountId);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("deactivated")]
    [InlineData("suspended")]
    [InlineData("platform")]
    public async Task ATemporaryPasswordThatIsNoLongerGood_SendsNoCode(string reason)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        (NewStaff staff, Guid membershipId, string temporary) = await s.CreatedAsync(admin);
        Guid accountId = await s.AccountOfAsync(staff.Login);
        switch (reason)
        {
            case "expired":
                s.Host.Clock.Advance(TimeSpan.FromHours(24));
                break;
            case "deactivated":
                using (HttpResponseMessage ended = await admin.PostIfMatchAsync(
                    $"{Members}/{membershipId}/deactivate", await ETagAsync(admin, membershipId)))
                {
                    Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
                }

                break;
            case "suspended":
                await s.ExecuteAsync("UPDATE dbo.Iam_Account SET AccountStatus = 'Suspended' WHERE AccountId = @account;", accountId);
                break;
        }

        int codes = s.Host.Codes.Count;
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage response = await SignInAsync(browser, staff.Login, temporary, platform: reason == "platform");

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.Equal(codes, s.Host.Codes.Count);
    }

    [Fact]
    public async Task AnotherCodeForATemporaryPassword_StaysInThatStep_AndEndsWithAReset()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        (NewStaff staff, Guid membershipId, string temporary) = await s.CreatedAsync(admin);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage started = await SignInAsync(browser, staff.Login, temporary);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        string oldCode = s.Host.Codes.Latest;
        s.Host.Clock.Advance(TimeSpan.FromSeconds(61));

        using HttpResponseMessage resent = await browser.PostAsync("/api/auth/staff/resend", null, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, resent.StatusCode);
        JsonElement body = await ReadBodyAsync(resent);
        Assert.True(body.GetProperty("passwordChangeRequired").GetBoolean());
        Assert.Equal($"{staff.Phone[..4]}***{staff.Phone[^4..]}", body.GetProperty("maskedPhone").GetString());
        string code = s.Host.Codes.Latest;
        await RefusedAsync(browser, "/api/auth/staff/otp", new { code }, HttpStatusCode.Unauthorized, "otp_rejected");
        await RefusedAsync(browser, "/api/auth/staff/password", new { code = oldCode == code ? Other(code) : oldCode, newPassword = staff.Password },
            HttpStatusCode.Unauthorized, "otp_rejected");

        using HttpResponseMessage reset = await s.ResetAsync(admin, membershipId, await ETagAsync(admin, membershipId));
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        int codes = s.Host.Codes.Count;
        s.Host.Clock.Advance(TimeSpan.FromSeconds(61));
        using HttpResponseMessage refused = await browser.PostAsync("/api/auth/staff/resend", null, Cancel);
        await AssertProblemAsync(refused, HttpStatusCode.Unauthorized, "password_required");
        Assert.Equal(codes, s.Host.Codes.Count);
    }

    /// <summary>The reset wins over a password change that was begun with the earlier temporary password.</summary>
    [Fact]
    public async Task AResetWhileThePasswordIsBeingChosen_VoidsThatAttempt()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        (NewStaff staff, Guid membershipId, string temporary) = await s.CreatedAsync(admin);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage started = await SignInAsync(browser, staff.Login, temporary);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        string code = s.Host.Codes.Latest;

        using HttpResponseMessage reset = await s.ResetAsync(admin, membershipId, await ETagAsync(admin, membershipId));
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        await RefusedAsync(browser, "/api/auth/staff/password", new { code, newPassword = staff.Password }, HttpStatusCode.Unauthorized, "otp_rejected");
    }

    [Fact]
    public async Task FiveWrongCodes_CloseTheAttempt_EvenForTheRightCode()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        (NewStaff staff, _, string temporary) = await s.CreatedAsync(admin);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage started = await SignInAsync(browser, staff.Login, temporary);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        string code = s.Host.Codes.Latest;

        for (int attempt = 0; attempt < 5; attempt++)
        {
            await RefusedAsync(browser, "/api/auth/staff/password", new { code = Other(code), newPassword = staff.Password }, HttpStatusCode.Unauthorized, "otp_rejected");
        }

        await RefusedAsync(browser, "/api/auth/staff/password", new { code, newPassword = staff.Password }, HttpStatusCode.Unauthorized, "otp_rejected");
    }

    /// <summary>A number an administrator typed must not take the portal away from its owner.</summary>
    [Fact]
    public async Task AnUnprovedNumber_DoesNotBlockItsOwnersPersonalSignIn()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        (NewStaff staff, _, _) = await s.CreatedAsync(admin);
        Guid staffAccount = await s.AccountOfAsync(staff.Login);
        await using AsyncServiceScope scope = s.Host.Services.CreateAsyncScope();
        PersonalSignIn personal = scope.ServiceProvider.GetRequiredService<PersonalSignIn>();
        TenantRequestContext tenant = new(s.Data.A.Broker.TenantId, s.Data.A.Broker.OrganizationId, "Synthetic", PathScoped: true);
        string mobile = "+98" + staff.Phone[1..];

        SignInStart start = await personal.StartAsync(tenant, mobile, Cancel);
        string? reference = await personal.CompleteAsync(tenant, start.Challenge!, mobile, s.Host.Codes.Latest, null, Cancel);

        Assert.NotNull(reference);
        await using IamDbContext iam = IamDbContext.Create(s.ConnectionString);
        byte[] key = s.Host.Services.GetRequiredService<PhoneProtector>().LookupKey(mobile);
        PhoneCredential own = await iam.PhoneCredentials.AsNoTracking()
            .SingleAsync(x => x.NormalizedPhoneKey == key && x.VerifiedAt != null, Cancel);
        s.Track(own.AccountId);
        Assert.NotEqual(staffAccount, own.AccountId);
    }

    private static Task<HttpResponseMessage> CreateAsync(HttpClient client, NewStaff staff, params string[] roles) =>
        client.PostWithKeyAsync(Accounts, new { loginIdentifier = staff.Login, mobile = staff.Phone, roles }, Guid.NewGuid().ToString());

    private static Task<HttpResponseMessage> SignInAsync(HttpClient browser, string login, string password, bool platform = false) =>
        browser.PostAsJsonAsync("/api/auth/staff/sign-in",
            new { loginIdentifier = login, password, captchaResponse = ApiTestHost.SyntheticCaptcha, platform }, Cancel);

    private static async Task RefusedAsync(HttpClient browser, string path, object body, HttpStatusCode status, string code)
    {
        using HttpResponseMessage response = await browser.PostAsJsonAsync(path, body, Cancel);
        await AssertProblemAsync(response, status, code);
    }

    private static string Other(string code) => code == "000000" ? "000001" : "000000";

    private static async Task<string> ETagAsync(HttpClient client, Guid membershipId)
    {
        using HttpResponseMessage response = await client.GetAsync($"{Members}/{membershipId}", Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response.Headers.ETag!.ToString();
    }

    private sealed record NewStaff(string Login, string Phone, string Password)
    {
        internal static NewStaff Create() => new(
            $"new-staff-{Guid.NewGuid():N}@example.invalid", $"0900{Random.Shared.Next(1_000_000, 9_999_999)}",
            $"Chosen-{Guid.NewGuid():N}");
    }

    private sealed class Scenario : IAsyncDisposable
    {
        private readonly HashSet<Guid> accounts = [];
        private int browsers = 1;

        private Scenario(string connectionString, TwoTenants data, ApiTestHost host)
        {
            ConnectionString = connectionString;
            Data = data;
            Host = host;
        }

        internal string ConnectionString { get; }

        internal TwoTenants Data { get; }

        internal ApiTestHost Host { get; }

        internal string AdministratorPhone { get; private set; } = string.Empty;

        internal static async Task<Scenario> StartAsync(SqlSchemaFixture schema)
        {
            string connectionString = schema.RequireConnectionString();
            return new Scenario(connectionString, await TwoTenants.SeedAsync(connectionString), await ApiTestHost.StartAsync(connectionString));
        }

        /// <summary>The seeded member as an administrator with a proved phone, for the fresh code.</summary>
        internal async Task<HttpClient> AdministratorAsync(SeededTenant tenant)
        {
            Broker broker = tenant.Broker;
            await Data.GrantRoleAsync(
                broker, RoleTypes.BrokerageAdmin,
                TenantOperations.ReadMembers, TenantOperations.ManageMembers, TenantOperations.AssignRoles);
            AdministratorPhone = $"+98900{Random.Shared.Next(1_000_000, 9_999_999)}";
            Guid phoneId = Guid.NewGuid();
            PhoneProtector phones = Host.Services.GetRequiredService<PhoneProtector>();
            await using (IamDbContext iam = IamDbContext.Create(ConnectionString))
            {
                iam.Add(new PhoneCredential
                {
                    PhoneCredentialId = phoneId, AccountId = broker.AccountId, ProtectedPhone = phones.Protect(phoneId, AdministratorPhone),
                    NormalizedPhoneKey = phones.LookupKey(AdministratorPhone), BindingState = "Current", VerifiedAt = Now, ValidFrom = Now,
                });
                await iam.SaveChangesAsync(Cancel);
            }

            return await Host.SignedInAsync(broker.AccountId, broker.MembershipId, broker.OrganizationId, AuthLevels.Mfa, NextAddress());
        }

        /// <summary>Each browser has an address of its own, so the tests do not share one sign-in allowance.</summary>
        internal async Task<HttpClient> BrowserAsync()
        {
            HttpClient browser = Host.AnonymousFromLoopback(NextAddress());
            await ApiTestHost.AddCsrfTokenAsync(browser);
            return browser;
        }

        internal async Task<(NewStaff Staff, Guid MembershipId, string TemporaryPassword)> CreatedAsync(HttpClient admin)
        {
            NewStaff staff = NewStaff.Create();
            using HttpResponseMessage response = await CreateAsync(admin, staff, RoleTypes.Broker);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            JsonElement body = await ReadBodyAsync(response);
            await AccountOfAsync(staff.Login);
            return (staff, body.GetProperty("member").GetProperty("membershipId").GetGuid(),
                body.GetProperty("temporaryPassword").GetString()!);
        }

        internal async Task ActivateAsync(NewStaff staff, string temporary)
        {
            using HttpClient browser = await BrowserAsync();
            using HttpResponseMessage started = await SignInAsync(browser, staff.Login, temporary);
            Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
            using HttpResponseMessage changed = await browser.PostAsJsonAsync(
                "/api/auth/staff/password", new { code = Host.Codes.Latest, newPassword = staff.Password }, Cancel);
            Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        }

        internal async Task<HttpResponseMessage> ResetAsync(HttpClient admin, Guid membershipId, string version)
        {
            using HttpResponseMessage started = await admin.PostAsJsonAsync("/api/auth/fresh-action", new
            {
                operation = "Member.ResetPassword", membershipId, version, captchaResponse = ApiTestHost.SyntheticCaptcha,
            }, Cancel);
            Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
            using HttpRequestMessage request = new(HttpMethod.Post, $"{Members}/{membershipId}/password-reset")
            {
                Content = JsonContent.Create(new { }),
            };
            request.Headers.TryAddWithoutValidation("If-Match", version);
            request.Headers.Add("X-Fresh-MFA-Code", Host.Codes.Latest);
            return await admin.SendAsync(request, Cancel);
        }

        internal async Task<Guid> AccountOfAsync(string login)
        {
            await using IamDbContext iam = IamDbContext.Create(ConnectionString);
            Guid accountId = await iam.StaffCredentials.AsNoTracking()
                .Where(x => x.LoginIdentifierKey == login).Select(x => x.AccountId).SingleAsync(Cancel);
            Track(accountId);
            return accountId;
        }

        internal void Track(Guid accountId) => accounts.Add(accountId);

        internal async Task<string> CredentialAsync(string login)
        {
            await using IamDbContext iam = IamDbContext.Create(ConnectionString);
            return JsonSerializer.Serialize(await iam.StaffCredentials.AsNoTracking().SingleAsync(x => x.LoginIdentifierKey == login, Cancel));
        }

        internal async Task GrantPlatformRoleAsync(Guid accountId)
        {
            await using IamDbContext iam = IamDbContext.Create(ConnectionString);
            iam.Add(new PlatformRoleGrant
            {
                PlatformGrantId = Guid.NewGuid(), AccountId = accountId, AuthorityDecisionId = Guid.NewGuid(),
                OwnerApprovalEvidenceId = Guid.NewGuid(), IdentityEvidenceId = Guid.NewGuid(),
                RoleCode = "PlatformSuperAdmin", GrantState = "Active", EffectiveFrom = Now,
            });
            await iam.SaveChangesAsync(Cancel);
        }

        internal async Task<List<AuditEnvelope>> AuditAsync()
        {
            await using AudDbContext audit = AudDbContext.Create(ConnectionString);
            Guid[] actors = [.. accounts, Data.A.Broker.AccountId, Data.B.Broker.AccountId];
            return await audit.AuditEnvelopes.IgnoreQueryFilters().AsNoTracking()
                .Where(x => actors.Contains(x.ActorAccountId!.Value) || actors.Contains(x.ResourceId!.Value)).ToListAsync(Cancel);
        }

        internal async Task ExecuteAsync(string sql, Guid account)
        {
            await using SqlConnection connection = new(ConnectionString);
            await connection.OpenAsync(CancellationToken.None);
            await using SqlCommand command = new(sql, connection);
            command.Parameters.AddWithValue("@account", account);
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }

        private IPAddress NextAddress() => IPAddress.Parse($"127.0.0.{Interlocked.Increment(ref browsers)}");

        public async ValueTask DisposeAsync()
        {
            await Host.DisposeAsync();
            // Removes the memberships first, then the accounts made here can go.
            await Data.DisposeAsync();
            foreach (Guid account in accounts)
            {
                await ExecuteAsync(
                    """
                    DELETE dbo.Iam_ReferenceSession WHERE AccountId = @account;
                    DELETE dbo.Iam_AuthenticationChallenge WHERE AccountId = @account;
                    DELETE dbo.Iam_PlatformRoleGrant WHERE AccountId = @account;
                    DELETE dbo.Iam_StaffCredential WHERE AccountId = @account;
                    DELETE dbo.Iam_PhoneCredential WHERE AccountId = @account;
                    DELETE dbo.Iam_Account WHERE AccountId = @account;
                    """, account);
            }
        }
    }
}
