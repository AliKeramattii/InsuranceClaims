using System.Security.Cryptography;
using InsuranceClaims.Host;
using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Case.Api;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Ntf.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;

namespace InsuranceClaims.Integration.Tests;

// Compiled only by Start-VisualReview. No connection string, endpoint or provider overrides from the caller.
internal static class VisualReview
{
    private const string Master = @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;Encrypt=Optional";
    private static string Secret() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public static async Task Main(string[] args)
    {
        string mount = args switch { [] => "", ["--mounted"] => "/insuranceclaims", _ => throw new ArgumentException() };
        string name = $"InsuranceClaims_Review_{Guid.NewGuid():N}";
        string connection = new SqlConnectionStringBuilder(Master) { InitialCatalog = name }.ConnectionString;
        await using SqlConnection master = new(Master);
        await master.OpenAsync();
        await new SqlCommand($"CREATE DATABASE [{name}]", master).ExecuteNonQueryAsync();
        Console.WriteLine($"Synthetic LocalDB: {name}");
        try
        {
            await new SqlCommand($"ALTER DATABASE [{name}] SET COMPATIBILITY_LEVEL = 150", master).ExecuteNonQueryAsync();
            await DatabaseSchema.MigrateAsync(connection);
            var tenants = await TwoTenants.SeedAsync(connection);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Development",
                ApplicationName = typeof(ApplicationComposition).Assembly.GetName().Name,
            });
            builder.Configuration.Sources.Clear();
            builder.Configuration.AddInMemoryCollection();
            foreach (var (key, value) in SqlAuthenticationTests.BrandConfiguration(tenants, mount))
                builder.Configuration[key] = value;
            builder.Configuration["ConnectionStrings:InsuranceClaims"] = connection;
            builder.Configuration["Authentication:OtpKey"] = Secret();
            builder.Configuration["Authentication:UseDevConsoleOtp"] = "true";
            builder.Configuration["Authentication:UseDevTestCaptcha"] = "true";
            builder.Configuration["Identity:PhoneProtectionKey"] = Secret();
            builder.Configuration["Files:UseDevLocalStore"] = "true";
            builder.Configuration["Files:UseDevScanner"] = "true";
            using var files = new TemporaryFolder();
            builder.Configuration["Files:DevStorePath"] = files.Path;
            builder.Configuration["AllowedHosts"] = "localhost";
            builder.Configuration[WebHostDefaults.StaticWebAssetsKey] =
                Path.Combine(AppContext.BaseDirectory, "InsuranceClaims.Host.staticwebassets.runtime.json");
            builder.WebHost.UseStaticWebAssets();
            builder.WebHost.ConfigureKestrel(server => server.ListenLocalhost(7543, endpoint => endpoint.UseHttps()));
            builder.Logging.ClearProviders();
            builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
            builder.Services.AddInsuranceClaimsUi();
            builder.Services.AddInsuranceClaimsModules(builder.Configuration);
            await using var app = builder.Build();
            app.UseInsuranceClaimsApi();
            app.MapInsuranceClaimsUi();
            await SeedAsync(connection, tenants, new PhoneProtector(builder.Configuration));
            await app.StartAsync();
            Console.WriteLine($"REVIEW https://localhost:7543{mount}/sign-in (Ctrl+C to stop)");
            if (Console.IsInputRedirected)
            {
                await Console.In.ReadLineAsync();
                await app.StopAsync();
            }
            else await app.WaitForShutdownAsync();
        }
        finally
        {
            // Only the new GUID database created successfully by this process. Never evict another connection.
            SqlConnection.ClearAllPools();
            await new SqlCommand($"DROP DATABASE [{name}]", master).ExecuteNonQueryAsync();
        }
    }

    private static async Task SeedAsync(string db, TwoTenants data, PhoneProtector phones)
    {
        var owner = data.A.Broker;
        var tenant = owner.TenantId;
        var id = data.A.CaseId;
        var insurer = Guid.NewGuid();
        var membership = Guid.NewGuid();
        int serial = 0;
        await using var iam = IamDbContext.Create(db);
        await using var org = OrgDbContext.Create(db);

        async Task<Guid> AccountAsync(string label, Guid? existing = null, bool personal = false)
        {
            Guid account = existing ?? Guid.NewGuid();
            if (!existing.HasValue)
                iam.Add(new Account { AccountId = account, AccountStatus = "Active", SecurityGeneration = 1, CreatedAt = Now });
            var number = $"0900000{++serial:D4}";
            var normalized = PhoneNumbers.Normalize(number)!;
            var phoneId = Guid.NewGuid();
            iam.Add(new PhoneCredential
            {
                AccountId = account, PhoneCredentialId = phoneId, BindingState = "Current", VerifiedAt = Now,
                ValidFrom = Now, ProtectedPhone = phones.Protect(phoneId, normalized), NormalizedPhoneKey = phones.LookupKey(normalized),
            });
            if (personal) Console.WriteLine($"Personal {label} {number}");
            else
            {
                var login = label + "@example.invalid";
                var password = Secret();
                iam.Add(SqlAuthenticationTests.NewCredential(account, login, new Passwords().Hash(password)));
                Console.WriteLine($"Staff {login} {password}");
            }
            await iam.SaveChangesAsync();
            return account;
        }

        async Task<Broker> MemberAsync(string login, string role, Guid organization)
        {
            var member = new Broker(await AccountAsync(login), organization, organization == insurer ? Guid.Empty : tenant, Guid.NewGuid());
            org.Add(new Membership
            {
                MembershipId = member.MembershipId, AccountId = member.AccountId, OrganizationId = organization,
                MembershipState = "Active", EffectiveFrom = Now,
            });
            await org.SaveChangesAsync();
            await GrantAsync(member, role);
            return member;
        }

        Task GrantAsync(Broker actor, string role) => data.GrantRoleAsync(actor, role,
            typeof(TenantOperations).GetProperties().Select(p => p.GetValue(null)).OfType<TenantOperation>()
                .Where(p => p.RoleTypes.Contains(role)).ToArray());

        Console.WriteLine("LOCAL DEVELOPMENT ONLY - synthetic evidence, OTP, CAPTCHA, file storage and scanner. Do not share.");
        var platform = await AccountAsync("platform");
        iam.Add(new PlatformRoleGrant
        {
            PlatformGrantId = Guid.NewGuid(), AccountId = platform, AuthorityDecisionId = Guid.NewGuid(),
            IdentityEvidenceId = Guid.NewGuid(), OwnerApprovalEvidenceId = Guid.NewGuid(), RoleCode = "PlatformSuperAdmin",
            GrantState = "Active", EffectiveFrom = Now,
        });
        await iam.SaveChangesAsync();
        await AccountAsync("broker", owner.AccountId);
        await AccountAsync("second", data.B.Broker.AccountId);
        await GrantAsync(owner, RoleTypes.Broker);
        await MemberAsync("office", RoleTypes.BrokerageAdmin, owner.OrganizationId);
        var reviewer = await MemberAsync("operator", RoleTypes.Operator, owner.OrganizationId);
        var assessor = await MemberAsync("assessor", RoleTypes.Assessor, owner.OrganizationId);
        var admin = await AccountAsync("carrier");
        var relation = await SqlClaimReviewCycleTests.SeedInsurerAsync(db, data, insurer, membership, admin);
        await GrantAsync(new Broker(admin, insurer, Guid.Empty, membership), RoleTypes.InsuranceCompanyAdmin);
        var sender = await MemberAsync("claims", RoleTypes.InsuranceClaimsOperator, insurer);
        foreach (var organization in await org.Organizations.ToArrayAsync())
            organization.DisplayName = organization.OrganizationId == insurer ? "بیمه آزمایشی" :
                organization.OrganizationId == owner.OrganizationId ? "کارگزاری آزمایشی الف" : "کارگزاری آزمایشی ب";
        await org.SaveChangesAsync();

        var scope = TestTenant.For(tenant);
        await using var cases = CaseDbContext.Create(db, scope);
        var main = await cases.CaseRecords.SingleAsync(x => x.CaseId == id);
        var input = new RegistrationInput(new AccidentFactsRequest("SingleVehicle", "Financial",
            DateTimeOffset.UtcNow.AddHours(-3), "میدان آزمایشی، ورودی شمالی", "09000000000", [new("تارا")]),
            relation.OrganizationRelationshipId, relation.ProposalVersionId);
        cases.Add(new Intake
        {
            IntakeId = Guid.NewGuid(), OwnerTenantId = tenant, SenderAccountId = sender.AccountId, InsurerOrganizationId = insurer,
            RelationshipId = input.RelationshipId, ProposalVersionId = input.ProposalVersionId, State = "Pending",
            SubmissionKey = Guid.NewGuid().ToString("N"), SubmittedAt = DateTimeOffset.UtcNow,
            Original = System.Text.Json.JsonSerializer.Serialize(input),
        });
        main.State = "Open";
        main.RegisteredAt = DateTimeOffset.UtcNow;
        main.LossKind = "Financial";
        main.AccidentKind = "SingleVehicle";
        main.ManualAddress = "میدان آزمایشی، پرونده مالی و ارجاع";
        main.AccidentOccurredAt = DateTimeOffset.UtcNow.AddDays(-2);
        cases.Add(new CaseVehicle { OwnerTenantId = tenant, CaseId = id, VehicleId = Guid.NewGuid(), Position = 1, VehicleModel = "دنا" });
        await cases.SaveChangesAsync();
        var request = Guid.NewGuid();
        var referral = await SqlClaimReviewCycleTests.SeedClaimAsync(db, data.A, insurer, relation, request);
        await using var claims = ClmDbContext.Create(db, scope);
        foreach (var sequence in new[] { 1, 2 })
            claims.Add(new ClaimReviewEvent
            {
                OwnerTenantId = tenant, ReferralId = referral, Sequence = sequence, ActorAccountId = sender.AccountId,
                Outcome = sequence == 1 ? "UnderReview" : "Accepted", OccurredAt = DateTimeOffset.UtcNow,
            });
        await claims.SaveChangesAsync();
        await SqlClaimDraftTests.SeedFinancialVersionsAsync(db, data.A, request, 125);
        await data.ExecuteAsync("UPDATE dbo.Clm_ClaimRequest SET State = 'Accepted' WHERE RequestId = @id", request);
        await SqlClaimReviewCycleTests.SeedClaimAsync(db, data.A, insurer, relation, Guid.NewGuid());
        await using var notifications = NtfDbContext.Create(db);
        await using var notices = NtfDbContext.ForDelivery(notifications.Database.GetDbConnection(), tenant);
        notices.Add(new InAppNotification
        {
            NotificationId = Guid.NewGuid(), OwnerTenantId = tenant, AccountId = owner.AccountId,
            MembershipId = owner.MembershipId, EventId = Guid.NewGuid(), EventType = "ExternalPaymentRecorded",
            SourceId = request, CreatedAt = DateTimeOffset.UtcNow, SmsState = "Suppressed",
        });
        await notices.SaveChangesAsync();

        await using var asm = AsmDbContext.Create(db, scope);
        foreach (var (state, loss, title) in new[] { ("Draft","Financial","پیش‌نویس"), ("Closed","Financial","مختومه"),
            ("Open","Bodily","بررسی جانی"), ("Open","Financial","عرضه"), ("Open","Both","ارزیابی فعال") })
        {
            var record = NewDraftCase(owner);
            record.State = state;
            record.AccidentKind = "SingleVehicle";
            record.ManualAddress = "خیابان آزمایشی، " + title;
            record.AccidentOccurredAt = DateTimeOffset.UtcNow.AddDays(-1);
            record.LossKind = loss;
            if (state != "Draft") record.RegisteredAt = DateTimeOffset.UtcNow;
            cases.Add(record);
            cases.Add(new CaseVehicle { OwnerTenantId = tenant, CaseId = record.CaseId, VehicleId = Guid.NewGuid(), Position = 1, VehicleModel = "تارا" });
            await cases.SaveChangesAsync();
            if (state != "Open" || loss == "Bodily") continue;
            cases.Add(new CaseReview { OwnerTenantId = tenant, CaseId = record.CaseId, ConfirmedAt = DateTimeOffset.UtcNow, ConfirmedByAccountId = reviewer.AccountId });
            await cases.SaveChangesAsync();
            var offer = Guid.NewGuid();
            asm.Add(new AssessmentOffer
            {
                OwnerTenantId = tenant, CaseId = record.CaseId, OfferId = offer, State = loss == "Both" ? "Accepted" : "Open",
                CreatedByAccountId = owner.AccountId, CreatedAt = DateTimeOffset.UtcNow, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
            });
            await asm.SaveChangesAsync();
            if (loss != "Both") continue;
            asm.Add(new Assignment
            {
                OwnerTenantId = tenant, CaseId = record.CaseId, OfferId = offer, AssignmentId = Guid.NewGuid(),
                State = "Active", AcceptedByAccountId = assessor.AccountId, AcceptedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
            });
            await asm.SaveChangesAsync();
            int position = 0;
            foreach (var role in new[] { "Owner", "Driver", "Injured" })
            {
                var account = await AccountAsync(role, personal: true);
                var party = Guid.NewGuid();
                cases.Add(new CaseParty { OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = party, Position = ++position,
                    FullName = "شخص آزمایشی " + position, Side = role == "Driver" ? "AtFaultParty" : "InjuredParty" });
                cases.Add(new CasePartyRole { OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = party, Role = role });
                cases.Add(new PersonalCaseGrant
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = party, AccountId = account,
                    GrantId = Guid.NewGuid(), DecisionReference = Guid.NewGuid(), EvidenceId = Guid.NewGuid(),
                    ApprovedByAccountId = reviewer.AccountId, EffectiveFrom = DateTimeOffset.UtcNow,
                });
                if (role == "Owner")
                    cases.Add(new Representation
                    {
                        OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = party, RequestId = Guid.NewGuid(),
                        ApplicantId = await AccountAsync("Representative", personal: true), ReviewerId = reviewer.AccountId,
                        DecisionId = Guid.NewGuid(), EvidenceId = Guid.NewGuid(), EvidenceVersionId = Guid.NewGuid(),
                        RequestedAt = Now, ReviewedAt = DateTimeOffset.UtcNow, EffectiveFrom = DateTimeOffset.UtcNow, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
                    });
                await cases.SaveChangesAsync();
            }
        }
    }
}
