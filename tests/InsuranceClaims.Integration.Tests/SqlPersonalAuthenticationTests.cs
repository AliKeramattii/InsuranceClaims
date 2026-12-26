using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Doc.Files;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Api;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlPersonalAuthenticationTests(SqlSchemaFixture schema)
{
    private const string SignInPath = "/api/auth/personal/sign-in";
    private const string OtpPath = "/api/auth/personal/otp";
    private const string SessionPath = "/api/auth/session";
    private const string ScopeA = "/b/test-a";
    private const string ScopeB = "/b/test-b";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FirstSignIn_CreatesOneAccountAndSession_WithoutOrganizationalAccess()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await HostAsync(connection, data);
        await using IamDbContext iam = IamDbContext.Create(connection);
        string mobile = NewMobile();
        byte[] key = host.Services.GetRequiredService<PhoneProtector>().LookupKey(mobile);
        CookieContainer firstCookies = new();
        CookieContainer secondCookies = new();
        using HttpClient first = await BrowserAsync(host, firstCookies);
        using HttpClient second = await BrowserAsync(host, secondCookies);

        using HttpResponseMessage started = await StartAsync(first, mobile);
        await AssertAcceptedAsync(started);
        Assert.False(await iam.PhoneCredentials.AnyAsync(x => x.NormalizedPhoneKey == key, Cancel));
        using HttpResponseMessage tooSoon = await StartAsync(second, "00" + mobile[1..]);
        await AssertProblemAsync(tooSoon, HttpStatusCode.TooManyRequests, "otp_requested_too_soon");
        Assert.Equal(1, host.Codes.Count);
        string code = host.Codes.Latest;
        using HttpResponseMessage otherBrowser = await CompleteAsync(second, mobile, code);
        await AssertProblemAsync(otherBrowser, HttpStatusCode.Unauthorized, "otp_rejected");

        string challenge = firstCookies.GetCookies(host.Address)[ChallengeName(data.A)]!.Value;
        SetCookie(secondCookies, host, ChallengeName(data.A), challenge);
        HttpResponseMessage[] results = await Task.WhenAll(
            CompleteAsync(first, mobile, code), CompleteAsync(second, "00" + mobile[1..], code));
        using HttpResponseMessage firstResult = results[0];
        using HttpResponseMessage secondResult = results[1];
        HttpClient signedIn = firstResult.StatusCode == HttpStatusCode.NoContent ? first : second;
        Assert.Single(results, x => x.StatusCode == HttpStatusCode.NoContent);
        HttpResponseMessage rejected = Assert.Single(results, x => x.StatusCode == HttpStatusCode.Unauthorized);
        await AssertProblemAsync(rejected, HttpStatusCode.Unauthorized, "otp_rejected");

        PhoneCredential phone = await iam.PhoneCredentials.SingleAsync(x => x.NormalizedPhoneKey == key, Cancel);
        Assert.NotNull(phone.VerifiedAt);
        ReferenceSession session = await iam.ReferenceSessions.SingleAsync(x => x.AccountId == phone.AccountId, Cancel);
        Assert.Equal("Personal", session.ContextKind);
        Assert.Equal(AuthLevels.Otp, session.AuthLevel);
        Assert.Null(session.MembershipId);
        Assert.Null(session.ActingOrganizationId);
        Assert.Equal(data.A.Broker.TenantId, session.PersonalTenantId);
        Assert.Equal(TimeSpan.FromHours(2), session.AbsoluteExpiresAt - session.EstablishedAt);
        Assert.Equal(TimeSpan.FromMinutes(15), session.IdleExpiresAt - session.EstablishedAt);
        Assert.False(await iam.StaffCredentials.AnyAsync(x => x.AccountId == phone.AccountId, Cancel));
        await using AudDbContext aud = AudDbContext.Create(connection);
        string[] actions = await aud.AuditEnvelopes.IgnoreQueryFilters()
            .Where(x => x.ActorAccountId == phone.AccountId).Select(x => x.ActionCode).ToArrayAsync(Cancel);
        Assert.Contains("PersonalAccount.Create", actions);
        Assert.Contains("PersonalOtp.Verify", actions);
        Assert.Contains("Session.SignIn", actions);

        using HttpResponseMessage current = await signedIn.GetAsync(ScopeA + SessionPath, Cancel);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        JsonElement body = await current.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal(AuthLevels.Otp, body.GetProperty("authLevel").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("organizationName").ValueKind);
        using HttpResponseMessage cases = await signedIn.GetAsync("/api/cases", Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, cases.StatusCode);
        host.Clock.Advance(TimeSpan.FromMinutes(16));
        using HttpResponseMessage expired = await signedIn.GetAsync(ScopeA + SessionPath, Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    [Theory]
    [InlineData("Current")]
    [InlineData("Conflicted")]
    [InlineData("Suspended")]
    [InlineData("Revoked")]
    [InlineData("Duplicate")]
    public async Task ExistingNumber_HasTheSameChallenge_AndOnlyACurrentUnambiguousActiveBindingCanSignIn(string state)
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await HostAsync(connection, data);
        await using IamDbContext iam = IamDbContext.Create(connection);
        string mobile = NewMobile();
        Guid accountId = data.A.Broker.AccountId;
        PhoneProtector protector = host.Services.GetRequiredService<PhoneProtector>();
        byte[] key = protector.LookupKey(mobile);
        DateTimeOffset now = host.Clock.GetUtcNow();
        iam.PhoneCredentials.Add(PhoneFor(accountId, state is "Conflicted" or "Revoked" ? state : "Current"));
        if (state == "Duplicate")
        {
            iam.PhoneCredentials.Add(PhoneFor(data.B.Broker.AccountId, "Current"));
        }
        if (state == "Suspended")
        {
            await iam.Accounts.Where(x => x.AccountId == accountId)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.AccountStatus, "Suspended"), Cancel);
        }
        await iam.SaveChangesAsync(Cancel);

        using HttpClient browser = await BrowserAsync(host, new CookieContainer());
        using HttpResponseMessage started = await StartAsync(browser, mobile);
        await AssertAcceptedAsync(started);
        using HttpResponseMessage completed = await CompleteAsync(browser, mobile, host.Codes.Latest);
        if (state == "Current")
        {
            Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
            ReferenceSession session = await iam.ReferenceSessions.SingleAsync(x => x.AccountId == accountId, Cancel);
            Assert.Null(session.MembershipId);
            using HttpResponseMessage caseDetails = await browser.GetAsync($"/api/cases/{data.A.CaseId}", Cancel);
            Assert.Equal(HttpStatusCode.Unauthorized, caseDetails.StatusCode);
        }
        else
        {
            await AssertProblemAsync(completed, HttpStatusCode.Unauthorized, "otp_rejected");
            Assert.False(completed.Headers.Contains("Set-Cookie"));
            Assert.False(await iam.ReferenceSessions.AnyAsync(x => x.AccountId == accountId, Cancel));
        }
        Assert.Equal(state == "Duplicate" ? 2 : 1,
            await iam.PhoneCredentials.CountAsync(x => x.NormalizedPhoneKey == key, Cancel));

        PhoneCredential PhoneFor(Guid account, string bindingState)
        {
            Guid id = Guid.NewGuid();
            return new PhoneCredential
            {
                PhoneCredentialId = id, AccountId = account, ProtectedPhone = protector.Protect(id, mobile),
                NormalizedPhoneKey = key, BindingState = bindingState, VerifiedAt = now, ValidFrom = now,
                RevokedAt = bindingState == "Revoked" ? now : null,
            };
        }
    }

    [Fact]
    public async Task Resend_RevokesThePreviousGenerationAndCarriesFailuresIntoLockout()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await HostAsync(connection, data);
        string mobile = NewMobile();
        CookieContainer cookies = new();
        using HttpClient browser = await BrowserAsync(host, cookies);
        using HttpResponseMessage first = await StartAsync(browser, mobile);
        await AssertAcceptedAsync(first);
        string oldCode = host.Codes.Latest;
        string oldChallenge = cookies.GetCookies(host.Address)[ChallengeName(data.A)]!.Value;
        await RejectWrongCodesAsync(oldCode, 2);

        host.Clock.Advance(TimeSpan.FromSeconds(61));
        using HttpResponseMessage replacement = await StartAsync(browser, mobile);
        await AssertAcceptedAsync(replacement);
        string code = host.Codes.Latest;
        CookieContainer replayCookies = new();
        using HttpClient replayBrowser = await BrowserAsync(host, replayCookies);
        SetCookie(replayCookies, host, ChallengeName(data.A), oldChallenge);
        using HttpResponseMessage replaced = await CompleteAsync(replayBrowser, mobile, oldCode);
        await AssertProblemAsync(replaced, HttpStatusCode.Unauthorized, "otp_rejected");
        await RejectWrongCodesAsync(code, 3);

        using HttpResponseMessage right = await CompleteAsync(browser, mobile, code);
        await AssertProblemAsync(right, HttpStatusCode.Unauthorized, "otp_rejected");
        using HttpResponseMessage locked = await StartAsync(browser, mobile);
        await AssertProblemAsync(locked, HttpStatusCode.TooManyRequests, "otp_temporarily_locked");

        async Task RejectWrongCodesAsync(string correct, int count)
        {
            string wrong = ((int.Parse(correct, CultureInfo.InvariantCulture) + 1) % 1_000_000)
                .ToString("D6", CultureInfo.InvariantCulture);
            for (int attempt = 0; attempt < count; attempt++)
            {
                using HttpResponseMessage response = await CompleteAsync(browser, mobile, wrong);
                await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "otp_rejected");
            }
        }
    }

    /// <summary>The limits belong to the number, so a registered one answers exactly like one nobody has used.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThreeCodesInTenMinutes_AreTheLimit_WhetherOrNotTheNumberIsRegistered(bool registered)
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await HostAsync(connection, data);
        string mobile = NewMobile();
        if (registered)
        {
            await BindPersonalPhoneAsync(connection, host, data, mobile);
        }

        using HttpClient browser = await BrowserAsync(host, new CookieContainer());
        using HttpResponseMessage first = await StartAsync(browser, mobile);
        await AssertAcceptedAsync(first);
        using HttpResponseMessage early = await StartAsync(browser, mobile);
        await AssertProblemAsync(early, HttpStatusCode.TooManyRequests, "otp_requested_too_soon");
        Assert.InRange(early.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 50, 60);
        for (int code = 0; code < 2; code++)
        {
            host.Clock.Advance(TimeSpan.FromSeconds(61));
            using HttpResponseMessage another = await StartAsync(browser, mobile);
            await AssertAcceptedAsync(another);
            JsonElement body = await ReadBodyAsync(another);
            double wait = (body.GetProperty("resendAt").GetDateTimeOffset() - host.Clock.GetUtcNow()).TotalSeconds;
            // A minute after the second code; after the third, until the first is ten minutes old.
            Assert.InRange(wait, code == 0 ? 50 : 460, code == 0 ? 60 : 478);
        }

        host.Clock.Advance(TimeSpan.FromSeconds(61));
        using HttpResponseMessage fourth = await StartAsync(browser, mobile);
        await AssertProblemAsync(fourth, HttpStatusCode.TooManyRequests, "otp_requested_too_soon");
        Assert.InRange(fourth.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 400, 417);
        Assert.Equal(3, host.Codes.Count);
        // The third code is untouched, and another number has its own limit.
        using HttpResponseMessage completed = await CompleteAsync(browser, mobile, host.Codes.Latest);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
        using HttpClient neighbour = await BrowserAsync(host, new CookieContainer());
        using HttpResponseMessage other = await StartAsync(neighbour, NewMobile());
        await AssertAcceptedAsync(other);

        host.Clock.Advance(TimeSpan.FromSeconds(418));
        using HttpResponseMessage later = await StartAsync(neighbour, mobile);
        await AssertAcceptedAsync(later);
    }

    [Fact]
    public async Task ExpiredCodeAndFailedDelivery_CannotEstablishAnAccount()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await HostAsync(connection, data);
        await using IamDbContext iam = IamDbContext.Create(connection);
        string mobile = NewMobile();
        byte[] key = host.Services.GetRequiredService<PhoneProtector>().LookupKey(mobile);
        using HttpClient browser = await BrowserAsync(host, new CookieContainer());
        using HttpResponseMessage started = await StartAsync(browser, mobile);
        await AssertAcceptedAsync(started);
        host.Clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        using HttpResponseMessage expired = await CompleteAsync(browser, mobile, host.Codes.Latest);
        await AssertProblemAsync(expired, HttpStatusCode.Unauthorized, "otp_rejected");

        host.Codes.Fails = true;
        using HttpResponseMessage failed = await StartAsync(browser, mobile);
        await AssertProblemAsync(failed, HttpStatusCode.ServiceUnavailable, "authentication_unavailable");
        Assert.False(failed.Headers.Contains("Set-Cookie"));
        Assert.False(await iam.PhoneCredentials.AnyAsync(x => x.NormalizedPhoneKey == key, Cancel));
        Assert.False(await iam.AuthenticationChallenges.AnyAsync(
            x => x.PersonalPhoneKey == key && x.ChallengeState == "Active", Cancel));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoTenantsKeepOtpCookiesSessionsAndBrandIndependent(bool dedicatedDomains)
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        string hostA = $"a-{Guid.NewGuid():N}.example.test";
        string hostB = $"b-{Guid.NewGuid():N}.example.test";
        if (dedicatedDomains)
        {
            await using OrgDbContext org = OrgDbContext.Create(connection);
            org.AddRange(new TenantDomain(hostA, data.A.Broker.TenantId, true),
                new TenantDomain(hostB, data.B.Broker.TenantId, true));
            await org.SaveChangesAsync(Cancel);
        }

        await using ApiTestHost host = await HostAsync(connection, data, proxy: dedicatedDomains);
        await using IamDbContext iam = IamDbContext.Create(connection);
        string mobile = NewMobile();
        Guid phoneId = Guid.NewGuid();
        PhoneProtector phones = host.Services.GetRequiredService<PhoneProtector>();
        DateTimeOffset now = host.Clock.GetUtcNow();
        iam.PhoneCredentials.Add(new PhoneCredential
        {
            PhoneCredentialId = phoneId, AccountId = data.A.Broker.AccountId, NormalizedPhoneKey = phones.LookupKey(mobile),
            ProtectedPhone = phones.Protect(phoneId, mobile), BindingState = "Current", VerifiedAt = now, ValidFrom = now,
        });
        await iam.SaveChangesAsync(Cancel);

        string scopeA = dedicatedDomains ? string.Empty : ScopeA;
        string scopeB = dedicatedDomains ? string.Empty : ScopeB;
        CookieContainer cookiesA = new();
        CookieContainer cookiesB = dedicatedDomains ? new() : cookiesA;
        using HttpClient a = await TenantBrowserAsync(cookiesA, scopeA, hostA);
        using HttpClient b = await TenantBrowserAsync(cookiesB, scopeB, hostB);
        using HttpResponseMessage startA = await StartAsync(a, mobile, scopeA);
        await AssertAcceptedAsync(startA);
        string codeA = host.Codes.Latest;
        string challengeA = IssuedCookie(startA, ChallengeName(data.A));

        // Even if a browser presents A's challenge under B's name, B cannot consume it.
        SetCookie(cookiesB, host, ChallengeName(data.B), challengeA);
        using HttpResponseMessage wrongOtp = await CompleteAsync(b, mobile, codeA, scopeB);
        await AssertProblemAsync(wrongOtp, HttpStatusCode.Unauthorized, "otp_rejected");
        using HttpResponseMessage startB = await b.PostAsJsonAsync(scopeB + SignInPath,
            new { mobile, tenantId = data.A.Broker.TenantId }, Cancel);
        await AssertAcceptedAsync(startB);
        string codeB = host.Codes.Latest;
        Assert.NotEqual(ChallengeName(data.A), ChallengeName(data.B));

        using HttpResponseMessage completedA = await CompleteAsync(a, mobile, codeA, scopeA);
        Assert.Equal(HttpStatusCode.NoContent, completedA.StatusCode);
        string sessionA = IssuedCookie(completedA, SessionCookie.PersonalCookieName(Destination(data.A)));
        SetCookie(cookiesB, host, SessionCookie.PersonalCookieName(Destination(data.B)), sessionA);
        using HttpResponseMessage stolen = await b.GetAsync(scopeB + SessionPath, Cancel);
        await AssertProblemAsync(stolen, HttpStatusCode.Unauthorized, "authentication_required");
        await ApiTestHost.AddCsrfTokenAsync(b, scopeB + "/api/auth/antiforgery");
        using HttpResponseMessage completedB = await b.PostAsJsonAsync(scopeB + OtpPath,
            new { mobile, code = codeB, tenantId = data.A.Broker.TenantId }, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, completedB.StatusCode);

        await AssertBrandAsync(a, scopeA, "Synthetic brand A");
        await AssertBrandAsync(b, scopeB, "Synthetic brand B");
        if (dedicatedDomains)
        {
            using HttpResponseMessage privateResource = await a.GetAsync("/api/cases", Cancel);
            Assert.Equal(HttpStatusCode.Forbidden, privateResource.StatusCode);
        }

        await ApiTestHost.AddCsrfTokenAsync(a, scopeA + "/api/auth/antiforgery");
        using HttpResponseMessage signOut = await a.PostAsync(scopeA + "/api/auth/sign-out-all", null, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, signOut.StatusCode);
        using HttpResponseMessage signedOut = await a.GetAsync(scopeA + SessionPath, Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);
        await AssertBrandAsync(b, scopeB, "Synthetic brand B");
        ReferenceSession[] sessions = await iam.ReferenceSessions
            .Where(x => x.AccountId == data.A.Broker.AccountId).ToArrayAsync(Cancel);
        Assert.Equal(2, sessions.Length);
        Assert.All(sessions, session => Assert.Null(session.MembershipId));
        Assert.Equal(data.B.Broker.TenantId, Assert.Single(sessions, x => x.SessionState == "Active").PersonalTenantId);

        async Task<HttpClient> TenantBrowserAsync(CookieContainer cookies, string scope, string domain)
        {
            HttpClient client = host.Anonymous(cookies);
            if (dedicatedDomains)
            {
                client.DefaultRequestHeaders.Host = "ingress.internal.test";
                client.DefaultRequestHeaders.Add("X-Forwarded-Host", domain);
                client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
            }
            else if (scope == ScopeB)
            {
                client.DefaultRequestHeaders.Add("X-Forwarded-Host", hostA);
                client.DefaultRequestHeaders.Add("X-Tenant-Id", data.A.Broker.TenantId.ToString());
            }
            await ApiTestHost.AddCsrfTokenAsync(client, scope + "/api/auth/antiforgery");
            return client;
        }
    }

    private static async Task AssertBrandAsync(HttpClient browser, string scope, string brand)
    {
        using HttpResponseMessage response = await browser.GetAsync(scope + SessionPath, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = await ReadBodyAsync(response);
        Assert.Equal(AuthLevels.Otp, body.GetProperty("authLevel").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("organizationName").ValueKind);
        Assert.Equal(brand, body.GetProperty("brand").GetProperty("productName").GetString());
        Assert.Equal(3, body.EnumerateObject().Count());
    }

    [Fact]
    public Task PersonalAccess_RequiresExactReviewedEvidenceAndEndsWhenTheGrantOrPartyChanges() =>
        CheckPersonalAccessAsync(verifierAvailable: true);

    [Fact]
    public Task PersonalAccess_CannotBeApprovedWithoutAnEvidenceVerifier() =>
        CheckPersonalAccessAsync(verifierAvailable: false);

    private static async Task BindPersonalPhoneAsync(string connection, ApiTestHost host, TwoTenants data, string mobile)
    {
        await using (IamDbContext iam = IamDbContext.Create(connection))
        {
            Guid phoneId = Guid.NewGuid();
            var phones = host.Services.GetRequiredService<PhoneProtector>();
            string normalized = PersonalSignIn.NormalizeMobile(mobile)!;
            DateTimeOffset now = host.Clock.GetUtcNow();
            iam.PhoneCredentials.Add(new PhoneCredential
            {
                PhoneCredentialId = phoneId, AccountId = data.B.Broker.AccountId,
                ProtectedPhone = phones.Protect(phoneId, normalized), NormalizedPhoneKey = phones.LookupKey(normalized),
                BindingState = "Current", VerifiedAt = now, ValidFrom = now,
            });
            await iam.SaveChangesAsync(Cancel);
        }
    }

    [Fact]
    public async Task PersonalIntake_RequiresIndependentAuthorityAndOnlyRegistersAtTheBrandedDestination()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        var approval = new RegistrationEvidence();
        await using ApiTestHost host = await HostAsync(connection, data, configure: services =>
            services.AddSingleton<IPersonalRegistrationEvidence>(approval));
        const string mobile = "09000000002";
        await BindPersonalPhoneAsync(connection, host, data, mobile);
        using var client = await BrowserAsync(host, new CookieContainer(), ScopeA);
        using var started = await StartAsync(client, mobile, ScopeA);
        await AssertAcceptedAsync(started);
        using var signed = await CompleteAsync(client, mobile, host.Codes.Latest, ScopeA);
        Assert.Equal(HttpStatusCode.NoContent, signed.StatusCode);
        await ApiTestHost.AddCsrfTokenAsync(client, ScopeA + "/api/auth/antiforgery");
        const string path = ScopeA + "/api/personal/registrations";
        var input = new
        {
            side = "InjuredParty", role = "Owner",
            facts = new { accidentKind = "SingleVehicle", lossKind = "Financial", accidentOccurredAt = host.Clock.GetUtcNow(),
                manualAddress = "Test", vehicles = new[] { new { vehicleModel = "Synthetic" } } },
        };
        using var denied = await client.PostWithKeyAsync(path, input, "personal-test");
        Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        Assert.Equal(1, await data.CaseCountAsync(data.A));
        approval.Authority = new(Guid.NewGuid(), data.A.Broker.AccountId, mobile, host.Clock.GetUtcNow().AddMinutes(5));
        using var saved = await client.PostWithKeyAsync(path, input, "personal-test");
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        var id = (await ReadBodyAsync(saved)).GetProperty("registeredCaseId").GetGuid();
        using var replay = await client.PostWithKeyAsync(path, input, "personal-test");
        Assert.Equal(id, (await ReadBodyAsync(replay)).GetProperty("registeredCaseId").GetGuid());
        Assert.Equal(2, await data.CaseCountAsync(data.A));
        Assert.Equal(1, await data.CaseCountAsync(data.B));
        Assert.Equal("CaseRegistered", Assert.Single(await data.HistoryAsync(id)).ChangeKind);
        using var noGrant = await client.GetAsync($"{ScopeA}/api/personal/cases/{id}", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, noGrant.StatusCode);
    }

    private sealed class RegistrationEvidence : IPersonalRegistrationEvidence
    {
        internal RegistrationAuthority? Authority { get; set; }
        public Task<RegistrationAuthority?> VerifyAsync(PersonalSessionScope session, string side, string role,
            DbTransaction transaction, CancellationToken token) => Task.FromResult(Authority);
    }

    [Fact]
    public async Task DirectDocumentResponse_IsBoundToTheAddressedPartyAndRequiresScanAndHumanReview()
    {
        const string mobile = "09000000002";
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        using TemporaryFolder folder = new();
        var scanner = new ScriptedScanner();
        var evidence = new TestPersonalEvidence(data.B.Broker.AccountId);
        var reviewEvidence = new PersonalResponseReviewEvidence();
        bool failDisclosure = false;
        await using ApiTestHost host = await HostAsync(connection, data, configure: services =>
        {
            services.AddSingleton<IPersonalCaseEvidence>(evidence);
            services.AddSingleton<IFreshMfaEvidence, TestGrantMfa>();
            services.AddSingleton<IPrivateFileStore>(new DevLocalFileStore(folder.Path, AppContext.BaseDirectory));
            services.AddSingleton<IFileScanner>(scanner);
            services.AddSingleton<IDocumentRequestReviewEvidence>(reviewEvidence);
            services.AddScoped<IDisclosureAudit>(provider => new PersonalDisclosureAudit(
                (IDisclosureAudit)provider.GetRequiredService<IAuditTrail>(), () => failDisclosure));
        });
        Guid owner = data.A.Broker.TenantId;
        Guid caseId = data.A.CaseId;
        Guid partyId = Guid.NewGuid();
        Guid otherParty = Guid.NewGuid();
        await using (CaseDbContext cases = CaseDbContext.Create(connection, TestTenant.For(owner)))
        {
            CaseRecord record = await cases.CaseRecords.SingleAsync(x => x.CaseId == caseId, Cancel);
            record.State = "Open";
            record.RegisteredAt = host.Clock.GetUtcNow();
            cases.CaseParties.AddRange(
                new CaseParty { OwnerTenantId = owner, CaseId = caseId, PartyId = partyId, Position = 1, Mobile = mobile },
                new CaseParty { OwnerTenantId = owner, CaseId = caseId, PartyId = otherParty, Position = 2, Mobile = mobile });
            cases.CasePartyRoles.AddRange(
                new CasePartyRole { OwnerTenantId = owner, CaseId = caseId, PartyId = partyId, Role = "Injured" },
                new CasePartyRole { OwnerTenantId = owner, CaseId = caseId, PartyId = otherParty, Role = "Driver" });
            await cases.SaveChangesAsync(Cancel);
        }
        await BindPersonalPhoneAsync(connection, host, data, mobile);
        using HttpClient personal = await PersonalAsync(ScopeA);
        using HttpClient otherTenant = await PersonalAsync(ScopeB);
        await data.GrantRoleAsync(data.A.Broker, RoleTypes.Broker, TenantOperations.ManagePersonalCaseGrants,
            TenantOperations.ReadDocumentRequests, TenantOperations.ManageDocumentRequests, TenantOperations.ReviewDocumentRequestItems);
        using HttpClient reviewer = await host.SignedInAsync(data.A.Broker.AccountId, data.A.Broker.MembershipId, data.A.Broker.OrganizationId);
        reviewer.DefaultRequestHeaders.Add("X-Fresh-MFA-Code", "123456");
        string root = $"/api/cases/{caseId}";
        string staffRequests = root + "/document-requests";
        string personalRequests = $"{ScopeA}/api/personal/cases/{caseId}/document-requests";
        using HttpResponseMessage requested = await reviewer.PostWithKeyAsync(staffRequests,
            new { items = new[] {
                new { description = "Evidence for the addressed person", recipientPartyId = partyId },
                new { description = "Evidence for another party", recipientPartyId = otherParty },
            } }, Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Created, requested.StatusCode);
        JsonElement created = await ReadBodyAsync(requested);
        Guid requestId = created.GetProperty("requestId").GetGuid();
        Guid itemId = created.GetProperty("items")[0].GetProperty("itemId").GetGuid();
        Guid otherItem = created.GetProperty("items")[1].GetProperty("itemId").GetGuid();
        string detail = $"{personalRequests}/{requestId}";
        string staffItem = $"{staffRequests}/{requestId}/items/{itemId}";
        string approval = $"{root}/parties/{partyId}/personal-grants";

        using (HttpResponseMessage denied = await personal.GetAsync(detail, Cancel))
        {
            await AssertProblemAsync(denied, HttpStatusCode.NotFound, "resource_unavailable");
        }
        string caseTag = await data.ETagAsync(data.A);
        Guid evidenceId = Guid.NewGuid();
        evidence.Review = new(owner, caseId, partyId, EntityTagHeaderValue.Parse(caseTag).Tag[1..^1],
            data.A.Broker.AccountId, data.A.Broker.MembershipId, evidenceId);
        using HttpResponseMessage approved = await PostVersionedJsonAsync(approval, new { evidenceId }, caseTag);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        string personalCases = ScopeA + "/api/personal/cases";
        failDisclosure = true;
        foreach (string path in new[] { personalCases, $"{personalCases}/{caseId}", personalRequests, detail })
        {
            using HttpResponseMessage blocked = await personal.GetAsync(path, Cancel);
            await AssertProblemAsync(blocked, HttpStatusCode.InternalServerError, "unexpected_failure");
            string body = await blocked.Content.ReadAsStringAsync(Cancel);
            Assert.DoesNotContain(caseId.ToString(), body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(requestId.ToString(), body, StringComparison.OrdinalIgnoreCase);
        }
        failDisclosure = false;
        using (HttpResponseMessage listed = await personal.GetAsync(personalRequests, Cancel))
        {
            Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
            Assert.Equal(requestId, Assert.Single((await ReadBodyAsync(listed)).GetProperty("items").EnumerateArray())
                .GetProperty("requestId").GetGuid());
        }
        using HttpResponseMessage own = await personal.GetAsync(detail, Cancel);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(itemId, Assert.Single((await ReadBodyAsync(own)).GetProperty("items").EnumerateArray())
            .GetProperty("itemId").GetGuid());
        string tag = own.Headers.ETag!.Tag;
        using (HttpResponseMessage foreign = await otherTenant.GetAsync($"{ScopeB}{detail[ScopeA.Length..]}", Cancel))
        using (HttpResponseMessage other = await SubmitAsync(otherItem, tag))
        {
            await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");
            await AssertProblemAsync(other, HttpStatusCode.NotFound, "resource_unavailable");
            Assert.Empty(folder.Files);
        }
        using (HttpResponseMessage badType = await SubmitAsync(itemId, tag, mediaType: "application/octet-stream"))
        {
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, badType.StatusCode);
            Assert.Empty(folder.Files);
        }

        await data.ExecuteAsync(
            "UPDATE dbo.Org_Organization SET AccessState = 'Suspended', SuspensionKind = 'Commercial' WHERE OrganizationId = @id;",
            data.A.Broker.OrganizationId);
        using (HttpResponseMessage historical = await personal.GetAsync(detail, Cancel))
        using (HttpResponseMessage paused = await SubmitAsync(itemId, tag))
        {
            Assert.Equal(HttpStatusCode.OK, historical.StatusCode);
            await AssertProblemAsync(paused, HttpStatusCode.Conflict, "organization_inactive");
            Assert.Empty(folder.Files);
        }
        await data.ExecuteAsync(
            "UPDATE dbo.Org_Organization SET AccessState = 'Active', SuspensionKind = NULL WHERE OrganizationId = @id;",
            data.A.Broker.OrganizationId);

        scanner.Answer = () => Task.FromResult(new FileScanResult(FileScanVerdict.Rejected, ScriptedScanner.Evidence));
        using HttpResponseMessage quarantined = await SubmitAsync(itemId, tag);
        Assert.Equal(HttpStatusCode.Created, quarantined.StatusCode);
        Assert.Equal("Quarantined", (await ReadBodyAsync(quarantined)).GetProperty("responseState").GetString());
        using (HttpResponseMessage stale = await SubmitAsync(itemId, tag))
        {
            await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");
        }
        scanner.Answer = () => Task.FromResult(new FileScanResult(FileScanVerdict.Clean, ScriptedScanner.Evidence));
        using HttpResponseMessage submitted = await SubmitAsync(itemId, quarantined.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.Created, submitted.StatusCode);
        Assert.Equal("Submitted", (await ReadBodyAsync(submitted)).GetProperty("responseState").GetString());

        using HttpResponseMessage reviews = await reviewer.GetAsync(staffItem + "/reviews", Cancel);
        Assert.Equal(HttpStatusCode.OK, reviews.StatusCode);
        JsonElement review = await ReadBodyAsync(reviews);
        Assert.Empty(review.GetProperty("items").EnumerateArray());
        JsonElement response = review.GetProperty("latestPersonalResponse");
        Guid documentId = response.GetProperty("documentId").GetGuid();
        Guid versionId = response.GetProperty("versionId").GetGuid();
        using (HttpResponseMessage genericDownload = await reviewer.GetAsync($"{root}/attachments/{documentId}/content", Cancel))
        using (HttpResponseMessage closedResponse = await SubmitAsync(itemId, submitted.Headers.ETag!.Tag))
        {
            await AssertProblemAsync(genericDownload, HttpStatusCode.NotFound, "resource_unavailable");
            await AssertProblemAsync(closedResponse, HttpStatusCode.Conflict, "document_response_not_open");
        }
        var reviewed = new { documentId, versionId, outcome = "Accepted", reason = "Synthetic human review" };
        using (HttpResponseMessage unverified = await PostVersionedJsonAsync(staffItem + "/reviews", reviewed, submitted.Headers.ETag!.Tag))
        {
            await AssertProblemAsync(unverified, HttpStatusCode.Conflict, "document_response_evidence_unavailable");
        }
        reviewEvidence.Version = versionId;
        using HttpResponseMessage accepted = await PostVersionedJsonAsync(staffItem + "/reviews", reviewed, submitted.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        using (HttpResponseMessage acceptedView = await personal.GetAsync(detail, Cancel))
        {
            Assert.Equal(HttpStatusCode.OK, acceptedView.StatusCode);
            JsonElement state = await ReadBodyAsync(acceptedView);
            Assert.Equal("Open", state.GetProperty("state").GetString());
            Assert.Equal("Accepted", state.GetProperty("items")[0].GetProperty("responseState").GetString());
        }
        using HttpResponseMessage revoked = await PostVersionedJsonAsync(approval + "/revoke",
            new { decisionReference = Guid.NewGuid() }, approved.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        using HttpResponseMessage revokedPost = await SubmitAsync(itemId, accepted.Headers.ETag!.Tag);
        await AssertProblemAsync(revokedPost, HttpStatusCode.NotFound, "resource_unavailable");
        foreach (string path in new[] { personalRequests, detail })
        {
            using HttpResponseMessage blocked = await personal.GetAsync(path, Cancel);
            await AssertProblemAsync(blocked, HttpStatusCode.NotFound, "resource_unavailable");
        }
        Assert.Equal(2, folder.Files.Length);
        await using AudDbContext audit = AudDbContext.Create(connection);
        Assert.Equal(2, await audit.AuditEnvelopes.IgnoreQueryFilters().CountAsync(x => x.OwnerTenantId == owner
            && x.ResourceId == requestId && x.ActorAccountId == data.B.Broker.AccountId
            && x.ActionCode == "DocumentRequest.SubmitPersonalResponse", Cancel));

        async Task<HttpClient> PersonalAsync(string scope)
        {
            HttpClient browser = await BrowserAsync(host, new CookieContainer(), scope);
            using HttpResponseMessage started = await StartAsync(browser, mobile, scope);
            await AssertAcceptedAsync(started);
            using HttpResponseMessage completed = await CompleteAsync(browser, mobile, host.Codes.Latest, scope);
            Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
            await ApiTestHost.AddCsrfTokenAsync(browser, scope + "/api/auth/antiforgery");
            return browser;
        }

        async Task<HttpResponseMessage> SubmitAsync(Guid item, string version, string mediaType = "application/pdf")
        {
            using HttpRequestMessage request = new(HttpMethod.Post, $"{detail}/items/{item}/responses")
            {
                Content = new ByteArrayContent("%PDF-synthetic"u8.ToArray()),
            };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
            request.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "synthetic.pdf" };
            request.Headers.TryAddWithoutValidation("If-Match", version);
            return await personal.SendAsync(request, Cancel);
        }

        async Task<HttpResponseMessage> PostVersionedJsonAsync(string url, object body, string version)
        {
            using HttpRequestMessage request = new(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
            request.Headers.TryAddWithoutValidation("If-Match", version);
            return await reviewer.SendAsync(request, Cancel);
        }
    }

    private sealed class PersonalResponseReviewEvidence : IDocumentRequestReviewEvidence
    {
        internal Guid? Version { get; set; }

        public Task<bool> IsVerifiedAsync(TenantContext reviewer, Guid caseId, Guid requestId, Guid itemId,
            Guid recipientPartyId, Guid documentId, Guid versionId, string outcome, DbTransaction transaction,
            CancellationToken cancellationToken) => Task.FromResult(Version == versionId && outcome == "Accepted");
    }

    private async Task CheckPersonalAccessAsync(bool verifierAvailable)
    {
        const string mobile = "09000000001";
        const string listPath = "/api/personal/cases";
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        var verifier = new TestPersonalEvidence(data.B.Broker.AccountId);
        await using ApiTestHost host = await HostAsync(connection, data, configure: services =>
        {
            services.AddSingleton<IFreshMfaEvidence, TestGrantMfa>();
            if (verifierAvailable)
            {
                services.AddSingleton<IPersonalCaseEvidence>(verifier);
            }
        });

        Guid partyId = Guid.NewGuid();
        Guid representativeId = Guid.NewGuid();
        await SeedPartiesAsync(data.A);
        await SeedPartiesAsync(data.B);
        await using (IamDbContext iam = IamDbContext.Create(connection))
        {
            Guid phoneId = Guid.NewGuid();
            var phones = host.Services.GetRequiredService<PhoneProtector>();
            string normalized = PersonalSignIn.NormalizeMobile(mobile)!;
            DateTimeOffset now = host.Clock.GetUtcNow();
            iam.PhoneCredentials.Add(new PhoneCredential
            {
                PhoneCredentialId = phoneId, AccountId = data.B.Broker.AccountId, ProtectedPhone = phones.Protect(phoneId, normalized),
                NormalizedPhoneKey = phones.LookupKey(normalized), BindingState = "Current", VerifiedAt = now, ValidFrom = now,
            });
            await iam.SaveChangesAsync(Cancel);
        }

        using HttpClient personalA = await SignInAsync(ScopeA);
        using HttpClient personalB = await SignInAsync(ScopeB);
        string detailA = $"{ScopeA}{listPath}/{data.A.CaseId}";
        string staffCase = $"/api/cases/{data.A.CaseId}";
        string command = $"{staffCase}/parties/{partyId}/personal-grants";
        string version = await data.ETagAsync(data.A);
        Guid evidenceId = Guid.NewGuid();

        await AssertNoCasesAsync(personalA, ScopeA);
        await AssertNoCasesAsync(personalB, ScopeB);
        using (HttpResponseMessage otpOnly = await personalA.GetAsync(detailA, Cancel))
        {
            await AssertProblemAsync(otpOnly, HttpStatusCode.NotFound, "resource_unavailable");
        }

        using HttpClient reviewer = await host.SignedInAsync(data.A.Broker.AccountId,
            data.A.Broker.MembershipId, data.A.Broker.OrganizationId);
        foreach (string personalPath in new[] { ScopeA + listPath, detailA })
        {
            using HttpResponseMessage staffOnly = await reviewer.GetAsync(personalPath, Cancel);
            await AssertProblemAsync(staffOnly, HttpStatusCode.Unauthorized, "authentication_required");
        }
        using (HttpResponseMessage unprivileged = await PostAsync(reviewer, command, new { evidenceId }, version))
        {
            await AssertProblemAsync(unprivileged, HttpStatusCode.Forbidden, "permission_denied");
        }
        await data.GrantRoleAsync(data.A.Broker, RoleTypes.Broker, TenantOperations.ManagePersonalCaseGrants);
        await data.GrantRoleAsync(data.B.Broker, RoleTypes.Broker, TenantOperations.ManagePersonalCaseGrants);
        using HttpClient otherReviewer = await host.SignedInAsync(data.B.Broker.AccountId,
            data.B.Broker.MembershipId, data.B.Broker.OrganizationId);
        using (HttpResponseMessage otherTenant = await PostAsync(otherReviewer, command, new { evidenceId }, version))
        {
            await AssertProblemAsync(otherTenant, HttpStatusCode.NotFound, "resource_unavailable");
        }
        using (HttpResponseMessage representative = await PostAsync(reviewer,
            $"{staffCase}/parties/{representativeId}/personal-grants", new { evidenceId }, version))
        {
            await AssertProblemAsync(representative, HttpStatusCode.Conflict, "direct_case_party_required");
        }
        using (HttpResponseMessage missingCsrf = await PostAsync(reviewer, command, new { evidenceId }, version, csrf: false))
        {
            await AssertProblemAsync(missingCsrf, HttpStatusCode.BadRequest, "antiforgery_rejected");
        }
        if (verifierAvailable)
        {
            using HttpResponseMessage freshRequired = await PostAsync(reviewer, command, new { evidenceId }, version, fresh: false);
            await AssertProblemAsync(freshRequired, HttpStatusCode.Forbidden, "fresh_mfa_required");
            verifier.Review = ReviewFor(evidenceId, version) with { CaseVersion = version };
        }
        HttpResponseMessage[] rejected = await Task.WhenAll(
            PostAsync(reviewer, command, new { evidenceId }, version), PostAsync(reviewer, command, new { evidenceId }, version));
        using HttpResponseMessage rejectedFirst = rejected[0];
        using HttpResponseMessage rejectedSecond = rejected[1];
        Assert.Equal(["409 personal_case_evidence_unavailable", "409 personal_case_evidence_unavailable"],
            await Task.WhenAll(rejected.Select(OutcomeAsync)));
        Assert.Equal(version, await data.ETagAsync(data.A));
        if (!verifierAvailable)
        {
            await AssertNoCasesAsync(personalA, ScopeA);
            return;
        }

        verifier.Review = ReviewFor(evidenceId, version);
        HttpResponseMessage[] attempts = await Task.WhenAll(
            PostAsync(reviewer, command, new { evidenceId }, version), PostAsync(reviewer, command, new { evidenceId }, version));
        using HttpResponseMessage first = attempts[0];
        using HttpResponseMessage second = attempts[1];
        string[] outcomes = await Task.WhenAll(attempts.Select(OutcomeAsync));
        Assert.Equal(["200", "412 stale_version"], outcomes.Order(StringComparer.Ordinal));
        HttpResponseMessage approved = Assert.Single(attempts, response => response.StatusCode == HttpStatusCode.OK);
        HttpResponseMessage stale = Assert.Single(attempts, response => response.StatusCode == HttpStatusCode.PreconditionFailed);
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");
        string currentVersion = approved.Headers.ETag!.Tag;
        Guid grantId = (await ReadBodyAsync(approved)).GetProperty("grantId").GetGuid();

        using (HttpResponseMessage listed = await personalA.GetAsync(ScopeA + listPath, Cancel))
        using (HttpResponseMessage direct = await personalA.GetAsync(detailA, Cancel))
        {
            Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
            Assert.Equal(HttpStatusCode.OK, direct.StatusCode);
            Assert.True(direct.Headers.CacheControl?.NoStore);
            JsonElement item = Assert.Single((await ReadBodyAsync(listed)).GetProperty("items").EnumerateArray());
            JsonElement detail = await ReadBodyAsync(direct);
            Assert.Equal(item.GetRawText(), detail.GetRawText());
            Assert.Equal(data.A.CaseId, detail.GetProperty("caseId").GetGuid());
            Assert.Equal("InProgress", detail.GetProperty("status").GetString());
            Assert.Equal(3, detail.EnumerateObject().Count());
            JsonElement party = Assert.Single(detail.GetProperty("parties").EnumerateArray());
            Assert.Equal(3, party.EnumerateObject().Count());
            Assert.Equal(partyId, party.GetProperty("partyId").GetGuid());
            Assert.Equal("InjuredParty", party.GetProperty("side").GetString());
            Assert.Equal("Injured", Assert.Single(party.GetProperty("roles").EnumerateArray()).GetString());
        }
        await AssertNoCasesAsync(personalB, ScopeB);
        using (HttpResponseMessage anotherCase = await personalA.GetAsync($"{ScopeA}{listPath}/{data.B.CaseId}", Cancel))
        using (HttpResponseMessage anotherDestination = await personalB.GetAsync($"{ScopeB}{listPath}/{data.A.CaseId}", Cancel))
        using (HttpResponseMessage staffDetail = await personalA.GetAsync(staffCase, Cancel))
        {
            await AssertProblemAsync(anotherCase, HttpStatusCode.NotFound, "resource_unavailable");
            await AssertProblemAsync(anotherDestination, HttpStatusCode.NotFound, "resource_unavailable");
            await AssertProblemAsync(staffDetail, HttpStatusCode.Unauthorized, "authentication_required");
        }

        using HttpResponseMessage revoked = await PostAsync(reviewer, command + "/revoke",
            new { decisionReference = Guid.NewGuid() }, currentVersion);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        currentVersion = revoked.Headers.ETag!.Tag;
        await AssertNoCasesAsync(personalA, ScopeA);
        using (HttpResponseMessage knownAndRevoked = await personalA.GetAsync(detailA, Cancel))
        {
            await AssertProblemAsync(knownAndRevoked, HttpStatusCode.NotFound, "resource_unavailable");
        }
        using (HttpResponseMessage replay = await PostAsync(reviewer, command, new { evidenceId }, currentVersion))
        {
            await AssertProblemAsync(replay, HttpStatusCode.Conflict, "personal_case_grant_conflict");
        }

        Guid newEvidence = Guid.NewGuid();
        verifier.Review = ReviewFor(newEvidence, currentVersion);
        using HttpResponseMessage renewed = await PostAsync(reviewer, command, new { evidenceId = newEvidence }, currentVersion);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        using HttpResponseMessage edited = await reviewer.PutIfMatchAsync(staffCase + "/parties",
            new { parties = new[] { new { partyId, fullName = "Corrected synthetic name", roles = new[] { "Injured" } } } },
            renewed.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        await AssertNoCasesAsync(personalA, ScopeA);

        // The same session can see a newly verified responsible party until its exact expiry.
        using HttpResponseMessage corrected = await reviewer.PutIfMatchAsync(staffCase + "/parties",
            new { parties = new[] { new { partyId, side = "AtFaultParty", roles = new[] { "Driver" } } } },
            edited.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, corrected.StatusCode);
        Guid timeLimitedEvidence = Guid.NewGuid();
        string correctedVersion = corrected.Headers.ETag!.Tag;
        verifier.Review = ReviewFor(timeLimitedEvidence, correctedVersion);
        verifier.ExpiresAt = host.Clock.GetUtcNow().AddMinutes(1);
        using HttpResponseMessage limited = await PostAsync(reviewer, command, new { evidenceId = timeLimitedEvidence }, correctedVersion);
        Assert.Equal(HttpStatusCode.OK, limited.StatusCode);
        using (HttpResponseMessage visible = await personalA.GetAsync(detailA, Cancel))
        {
            Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
            JsonElement party = Assert.Single((await ReadBodyAsync(visible)).GetProperty("parties").EnumerateArray());
            Assert.Equal("AtFaultParty", party.GetProperty("side").GetString());
        }
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        await AssertNoCasesAsync(personalA, ScopeA);
        using (HttpResponseMessage expired = await personalA.GetAsync(detailA, Cancel))
        {
            await AssertProblemAsync(expired, HttpStatusCode.NotFound, "resource_unavailable");
        }

        var audit = await data.AuditAsync(data.A);
        Assert.Single(audit, x => x.ResourceId == grantId && x.ActionCode == "Case.PersonalGrant.Approve");
        Assert.Single(audit, x => x.ResourceId == grantId && x.ActionCode == "Case.PersonalGrant.Revoke");
        Assert.Single(audit, x => x.ActionCode == "Case.PersonalGrant.Revoke" && x.OutcomeCode == "PartyChanged");
        var personalAudit = await data.AuditAsync(data.B);
        AuditEnvelope listDisclosure = Assert.Single(personalAudit, x => x.ActionCode == "Case.ListPersonal");
        Assert.Equal(data.A.Broker.TenantId, listDisclosure.ResourceId);
        AuditEnvelope[] detailDisclosures = [.. personalAudit.Where(x => x.ActionCode == "Case.ReadPersonal")];
        Assert.Equal(2, detailDisclosures.Length);
        Assert.All(detailDisclosures, disclosure => Assert.Equal(data.A.CaseId, disclosure.ResourceId));
        Assert.All(detailDisclosures.Append(listDisclosure), disclosure =>
        {
            Assert.Equal("B", disclosure.EvidenceClass);
            Assert.Equal("SensitiveAccess", disclosure.AuditKind);
            Assert.Equal(data.B.Broker.AccountId, disclosure.ActorAccountId);
            Assert.Equal(data.A.Broker.TenantId, disclosure.OwnerTenantId);
        });

        PersonalCaseReview ReviewFor(Guid id, string etag) =>
            new(data.A.Broker.TenantId, data.A.CaseId, partyId, EntityTagHeaderValue.Parse(etag).Tag[1..^1],
                data.A.Broker.AccountId, data.A.Broker.MembershipId, id);

        static async Task<string> OutcomeAsync(HttpResponseMessage response)
        {
            string status = ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
            if (response.Content.Headers.ContentType?.MediaType == ApiProblem.ContentType)
            {
                JsonElement problem = await ReadBodyAsync(response);
                return $"{status} {problem.GetProperty("code").GetString()}";
            }
            return status;
        }

        async Task<HttpClient> SignInAsync(string scope)
        {
            HttpClient browser = await BrowserAsync(host, new CookieContainer(), scope);
            using HttpResponseMessage started = await StartAsync(browser, mobile, scope);
            await AssertAcceptedAsync(started);
            using HttpResponseMessage completed = await CompleteAsync(browser, mobile, host.Codes.Latest, scope);
            Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
            return browser;
        }

        async Task SeedPartiesAsync(SeededTenant tenant)
        {
            Guid owner = tenant.Broker.TenantId;
            Guid caseId = tenant.CaseId;
            await using CaseDbContext cases = CaseDbContext.Create(connection, TestTenant.For(owner));
            CaseRecord record = await cases.CaseRecords.SingleAsync(x => x.CaseId == caseId, Cancel);
            record.State = "Open";
            record.RegisteredAt = host.Clock.GetUtcNow();
            cases.CaseParties.AddRange(
                new CaseParty { OwnerTenantId = owner, CaseId = caseId, PartyId = partyId, Position = 1,
                    FullName = "Synthetic participant", Side = "InjuredParty", Mobile = mobile },
                new CaseParty { OwnerTenantId = owner, CaseId = caseId, PartyId = representativeId, Position = 2,
                    FullName = "Synthetic third party", Mobile = mobile });
            cases.CasePartyRoles.AddRange(
                new CasePartyRole { OwnerTenantId = owner, CaseId = caseId, PartyId = partyId, Role = "Injured" },
                new CasePartyRole { OwnerTenantId = owner, CaseId = caseId, PartyId = partyId, Role = "Representative" },
                new CasePartyRole { OwnerTenantId = owner, CaseId = caseId, PartyId = representativeId, Role = "Representative" });
            await cases.SaveChangesAsync(Cancel);
        }

        static async Task AssertNoCasesAsync(HttpClient browser, string scope)
        {
            using HttpResponseMessage response = await browser.GetAsync(scope + listPath, Cancel);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Empty((await ReadBodyAsync(response)).GetProperty("items").EnumerateArray());
        }

        static async Task<HttpResponseMessage> PostAsync(HttpClient client, string url, object body, string version,
            bool fresh = true, bool csrf = true)
        {
            using HttpRequestMessage request = new(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
            request.Headers.TryAddWithoutValidation("If-Match", version);
            if (fresh)
            {
                request.Headers.Add("X-Fresh-MFA-Code", "123456");
            }
            if (!csrf)
            {
                request.Headers.Add("X-CSRF-TOKEN", "invalid");
            }
            return await client.SendAsync(request, Cancel);
        }
    }

    private sealed class TestPersonalEvidence(Guid accountId) : IPersonalCaseEvidence
    {
        internal PersonalCaseReview? Review { get; set; }
        internal DateTimeOffset? ExpiresAt { get; set; }

        public Task<VerifiedPersonalCaseEvidence?> ResolveAsync(PersonalCaseReview review, DbTransaction transaction,
            CancellationToken cancellationToken) =>
            Task.FromResult<VerifiedPersonalCaseEvidence?>(review == Review ? new(accountId, Guid.NewGuid(), ExpiresAt) : null);
    }

    private sealed class PersonalDisclosureAudit(IDisclosureAudit inner, Func<bool> fail) : IDisclosureAudit
    {
        public Task RecordDisclosureAsync(AuditEffect disclosure, CancellationToken cancellationToken) =>
            fail() ? throw new InvalidOperationException("Synthetic audit failure.")
                : inner.RecordDisclosureAsync(disclosure, cancellationToken);
    }

    private sealed class TestGrantMfa : IFreshMfaEvidence
    {
        public Task<bool> IsValidAsync(HttpContext request, string operationCode, CancellationToken cancellationToken) =>
            Task.FromResult(request.Request.Headers["X-Fresh-MFA-Code"] == "123456");
    }

    private static string IssuedCookie(HttpResponseMessage response, string name) =>
        Assert.Single(response.Headers.GetValues("Set-Cookie"), x => x.StartsWith(name + "=", StringComparison.Ordinal))
            .Split(';', 2)[0][(name.Length + 1)..];

    private static async Task<HttpClient> BrowserAsync(ApiTestHost host, CookieContainer cookies, string scope = ScopeA)
    {
        HttpClient browser = host.Anonymous(cookies);
        await ApiTestHost.AddCsrfTokenAsync(browser, scope + "/api/auth/antiforgery");
        return browser;
    }

    private static Task<HttpResponseMessage> StartAsync(HttpClient browser, string mobile, string scope = ScopeA) =>
        browser.PostAsJsonAsync(scope + SignInPath, new { mobile }, Cancel);

    private static Task<HttpResponseMessage> CompleteAsync(HttpClient browser, string mobile, string code, string scope = ScopeA) =>
        browser.PostAsJsonAsync(scope + OtpPath, new { mobile, code }, Cancel);

    private static void SetCookie(CookieContainer cookies, ApiTestHost host, string name, string value) =>
        cookies.Add(host.Address, new Cookie(name, value, "/") { Secure = true });

    private static TenantRequestContext Destination(SeededTenant tenant) =>
        new(tenant.Broker.TenantId, tenant.Broker.OrganizationId, "Synthetic tenant");

    private static string ChallengeName(SeededTenant tenant) => AuthEndpoints.PersonalChallengeName(Destination(tenant));

    private static Task<ApiTestHost> HostAsync(string connection, TwoTenants data, bool proxy = false,
        Action<IServiceCollection>? configure = null)
    {
        Dictionary<string, string> configuration = new()
        {
            ["Branding:Brokerages:test-a:OrganizationId"] = data.A.Broker.OrganizationId.ToString(),
            ["Branding:Brokerages:test-a:ProductName"] = "Synthetic brand A",
            ["Branding:Brokerages:test-b:OrganizationId"] = data.B.Broker.OrganizationId.ToString(),
            ["Branding:Brokerages:test-b:ProductName"] = "Synthetic brand B",
        };
        if (proxy)
        {
            configuration["TenantRouting:ProxyHost"] = "ingress.internal.test";
            configuration["TenantRouting:TrustedProxies:0"] = "127.0.0.1";
            configuration["AllowedHosts"] = "*";
        }

        return ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            WithProviders = true,
            Configuration = configuration,
            ConfigureServices = configure,
        });
    }

    private static async Task AssertAcceptedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        string cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"),
            x => x.StartsWith(AuthEndpoints.PersonalChallengeCookie + "_", StringComparison.Ordinal));
        Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal(["expiresAt", "resendAt"], body.EnumerateObject().Select(x => x.Name));
    }

    // The test delivery adapter never sends SMS. Use an unassigned country code.
    private static string NewMobile() => "+999" + RandomNumberGenerator.GetInt32(1_000_000_000)
        .ToString("D9", CultureInfo.InvariantCulture);
}
