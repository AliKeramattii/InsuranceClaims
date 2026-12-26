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
using InsuranceClaims.Integration.Tests.Review;
using InsuranceClaims.Modules.Doc.Persistence;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;

namespace InsuranceClaims.Integration.Tests;

// Compiled only by Start-VisualReview. No connection string, endpoint or provider overrides from the caller.
internal static class VisualReview
{
    private const string Master = @"Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true;Encrypt=Optional";
    private static string Secret() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public static async Task Main(string[] args)
    {
        // Arguments: [--mounted] [--profile visual|realistic|performance]. Visual is the default; larger sizes are opt-in.
        string mount = "";
        ReviewProfile profile = ReviewProfile.Visual;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--mounted") mount = "/insuranceclaims";
            else if (args[i] == "--profile" && i + 1 < args.Length) profile = ReviewProfile.Parse(args[++i]);
            else throw new ArgumentException("Usage: [--mounted] [--profile visual|realistic|performance]");
        }
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        // A second host (root beside mounted, or beside a reviewer's own session) may choose another local port.
        int port = Environment.GetEnvironmentVariable("IC_REVIEW_PORT") is { Length: > 0 } requested
            ? int.TryParse(requested, out int chosen) && chosen is >= 1024 and <= 65535 ? chosen : throw new ArgumentException("IC_REVIEW_PORT must be 1024-65535.")
            : 7543;
        // The database and its file folder share one identifier, so -Cleanup can pair them safely.
        string run = Guid.NewGuid().ToString("N");
        string name = $"InsuranceClaims_Review_{run}";
        string? fileFolder = null;
        string connection = new SqlConnectionStringBuilder(Master) { InitialCatalog = name }.ConnectionString;
        await using SqlConnection master = new(Master);
        await master.OpenAsync();
        await new SqlCommand($"CREATE DATABASE [{name}]", master).ExecuteNonQueryAsync();
        Console.WriteLine($"Synthetic LocalDB: {name}");
        try
        {
            await new SqlCommand($"ALTER DATABASE [{name}] SET COMPATIBILITY_LEVEL = 150", master).ExecuteNonQueryAsync();
            await DatabaseSchema.MigrateAsync(connection);
            Console.WriteLine($"Profile {profile.Name}: seeding synthetic data. Larger profiles take longer.");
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
            // A review-only folder name, so Start-VisualReview -Cleanup can never touch test or product files.
            string files = Path.Combine(Path.GetTempPath(), "ic-review-files-" + run);
            Directory.CreateDirectory(files);
            fileFolder = files;
            builder.Configuration["Files:DevStorePath"] = files;
            builder.Configuration["AllowedHosts"] = "localhost";
            builder.Configuration[WebHostDefaults.StaticWebAssetsKey] =
                Path.Combine(AppContext.BaseDirectory, "InsuranceClaims.Host.staticwebassets.runtime.json");
            builder.WebHost.UseStaticWebAssets();
            builder.WebHost.ConfigureKestrel(server => server.ListenLocalhost(port, endpoint => endpoint.UseHttps()));
            builder.Logging.ClearProviders();
            builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
            builder.Services.AddInsuranceClaimsUi();
            builder.Services.AddInsuranceClaimsModules(builder.Configuration);
            await using var app = builder.Build();
            app.UseInsuranceClaimsApi();
            app.MapInsuranceClaimsUi();
            await SeedAsync(connection, tenants, new PhoneProtector(builder.Configuration), profile, files);
            await app.StartAsync();
            Console.WriteLine($"REVIEW https://localhost:{port}{mount}/sign-in (Ctrl+C to stop)");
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
            if (fileFolder is not null && Directory.Exists(fileFolder)) Directory.Delete(fileFolder, recursive: true);
            Console.WriteLine("Review database and synthetic files removed.");
        }
    }

    private static async Task SeedAsync(string db, TwoTenants data, PhoneProtector phones, ReviewProfile profile, string files)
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
        var now = DateTimeOffset.UtcNow;
        await using var cases = CaseDbContext.Create(db, scope);
        await using var docs = DocDbContext.Create(db, scope);
        await using var asm = AsmDbContext.Create(db, scope);
        await using var claims = ClmDbContext.Create(db, scope);
        var index = new List<(int Number, string Role, string Label)>();

        // The two drafts TwoTenants made keep their random identifiers; only their text is made Persian.
        foreach (var (draft, text) in new[] { (id, "پیش‌نویس ناتمام بدون جزئیات"), (data.B.CaseId, "پیش‌نویس کارگزاری ب") })
            await data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET ManualAddress = N'" + text + "' WHERE CaseId = @id", draft);

        CaseRecord Add(int number, string state, string loss, string label, string role, int daysAgo, string accident = "SingleVehicle",
            params string[] vehicles)
        {
            var created = now.AddDays(-daysAgo).AddHours(-number);
            var record = NewDraftCase(owner);
            record.CaseId = ReviewDataset.Scenario(number);
            record.State = state;
            record.CreatedAt = created;
            record.AccidentKind = accident;
            record.LossKind = loss;
            record.ManualAddress = $"تهران، خیابان آزمایشی، سناریوی {ReviewDataset.Fa(number)}: {label}";
            record.Latitude = 35.70m + number / 1000m;
            record.Longitude = 51.40m + number / 1000m;
            record.AccidentOccurredAt = created.AddHours(-5);
            if (state != "Draft") record.RegisteredAt = created.AddMinutes(40);
            cases.Add(record);
            int position = 0;
            foreach (var model in vehicles.Length == 0 ? new[] { "تارا" } : vehicles)
                cases.Add(new CaseVehicle { OwnerTenantId = tenant, CaseId = record.CaseId, VehicleId = Guid.NewGuid(), Position = ++position, VehicleModel = model });
            if (state != "Draft")
                cases.Add(new CaseHistory
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, ChangeId = Guid.NewGuid(), ChangeKind = "CaseRegistered",
                    BeforeState = "Draft", AfterState = "Open", ActorAccountId = owner.AccountId,
                    ActingOrganizationId = owner.OrganizationId, OccurredAt = record.RegisteredAt!.Value,
                });
            index.Add((number, role, label));
            return record;
        }

        void Confirm(CaseRecord record) => cases.Add(new CaseReview
        {
            OwnerTenantId = tenant, CaseId = record.CaseId, ConfirmedAt = record.RegisteredAt!.Value.AddHours(3),
            ConfirmedByAccountId = reviewer.AccountId, Note = "مدارک پایه کامل است.",
        });

        Guid Party(CaseRecord record, int position, string name, string side, int? vehicle, params string[] roles)
        {
            var party = Guid.NewGuid();
            cases.Add(new CaseParty
            {
                OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = party, Position = position, FullName = name, Side = side,
                VehiclePosition = vehicle,
            });
            foreach (var role in roles)
                cases.Add(new CasePartyRole { OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = party, Role = role });
            return party;
        }

        var pending = new List<(Document Document, Guid Version)>();
        (Guid Document, Guid Version) File(CaseRecord record, string sample, string media, string display, Guid? assignment = null)
        {
            byte[] content = ReviewDataset.Sample(sample);
            var fileId = Guid.NewGuid();
            var path = Path.Combine(files, $"{tenant:N}", $"{fileId:N}");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllBytes(path, content);
            var document = new Document
            {
                OwnerTenantId = tenant, CaseId = record.CaseId, DocumentId = Guid.NewGuid(), DocumentCategory = "CaseAttachment",
                SourceAssignmentId = assignment, CreatedAt = record.RegisteredAt ?? record.CreatedAt,
            };
            var version = Guid.NewGuid();
            docs.AddRange(new FileObject
            {
                OwnerTenantId = tenant, CaseId = record.CaseId, FileId = fileId, StorageRef = $"{tenant:N}/{fileId:N}",
                ByteLength = content.Length, ValidatedMediaType = media, ContentSha256 = SHA256.HashData(content),
                InspectionEvidenceRef = "dev-scanner:not-a-real-scan", AvailabilityState = "Available", CreatedAt = document.CreatedAt,
            }, document, new DocumentVersion
            {
                OwnerTenantId = tenant, CaseId = record.CaseId, DocumentId = document.DocumentId, VersionId = version, FileId = fileId,
                VersionDisposition = "Current", DisplayName = display, CreatedByAccountId = (assignment is null ? owner : assessor).AccountId, CreatedAt = document.CreatedAt,
            });
            pending.Add((document, version));
            return (document.DocumentId, version);
        }

        async Task SaveAsync()
        {
            await cases.SaveChangesAsync();
            await docs.SaveChangesAsync();
            foreach (var (document, version) in pending) document.CurrentVersionId = version;
            pending.Clear();
            await docs.SaveChangesAsync();
            await asm.SaveChangesAsync();
            await claims.SaveChangesAsync();
        }

        // S01: the registered financial case with an accepted claim, two referrals, payments and a discrepancy.
        var main = Add(1, "Open", "Financial", "مالی ثبت‌شده با ارجاع، پرداخت و مغایرت", "broker", 12, "TwoVehicle", "دنا", "پژو ۲۰۶");
        Confirm(main);
        Party(main, 2, "رانندهٔ مقصر نمونه", "AtFaultParty", 2, "Driver", "Owner");
        cases.Add(new CaseInsurancePolicy
        {
            OwnerTenantId = tenant, CaseId = main.CaseId, Side = "AtFaultParty", Coverage = "ThirdParty", InsurerName = "بیمه آزمایشی",
            PolicyNumber = "SYN-S01-3P", ValidFrom = DateOnly.FromDateTime(now.AddDays(-200).UtcDateTime), ValidTo = DateOnly.FromDateTime(now.AddDays(160).UtcDateTime),
        });
        var receipt = File(main, "payment-receipt.pdf", "application/pdf", "رسید-پرداخت.pdf");
        File(main, "damage-front.jpg", "image/jpeg", "تصویر-جلو.jpg");
        File(main, "policy-scan.png", "image/png", "بیمه‌نامه-اسکن.png");
        await SaveAsync();
        var s01 = data.A with { CaseId = main.CaseId, DocumentId = receipt.Document, FileId = Guid.Empty };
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
        await cases.SaveChangesAsync();
        var request = Guid.NewGuid();
        var referral = await SqlClaimReviewCycleTests.SeedClaimAsync(db, s01, insurer, relation, request);
        foreach (var sequence in new[] { 1, 2 })
            claims.Add(new ClaimReviewEvent
            {
                OwnerTenantId = tenant, ReferralId = referral, Sequence = sequence, ActorAccountId = sender.AccountId,
                Outcome = sequence == 1 ? "UnderReview" : "Accepted", OccurredAt = DateTimeOffset.UtcNow,
            });
        await claims.SaveChangesAsync();
        await SqlClaimDraftTests.SeedFinancialVersionsAsync(db, s01, request, 125);
        await data.ExecuteAsync("UPDATE dbo.Clm_ClaimRequest SET State = 'Accepted' WHERE RequestId = @id", request);
        await SqlClaimReviewCycleTests.SeedClaimAsync(db, s01, insurer, relation, Guid.NewGuid());
        var disputed = Guid.NewGuid();
        claims.Payments.Add(new ClaimPayment
        {
            OwnerTenantId = tenant, CaseId = main.CaseId, RequestId = request, PaymentId = disputed,
            PayerOrganizationId = insurer, RecordingOrganizationId = owner.OrganizationId,
        });
        claims.PaymentVersions.Add(new ClaimPaymentVersion
        {
            OwnerTenantId = tenant, CaseId = main.CaseId, RequestId = request, PaymentId = disputed, VersionNumber = 1,
            AmountRials = 30, State = "Discrepancy", PaymentDate = DateOnly.FromDateTime(now.UtcDateTime),
            RecordedByAccountId = owner.AccountId, RecordedAt = now,
        });
        claims.PaymentDiscrepancies.Add(new ClaimPaymentDiscrepancy
        {
            OwnerTenantId = tenant, CaseId = main.CaseId, RequestId = request, PaymentId = disputed, DiscrepancyId = Guid.NewGuid(),
            PaymentVersionNumber = 1, Reason = "مبلغ واریز با اعلام بیمه‌گر هم‌خوان نیست.", ReportedAt = now,
            ReportedByAccountId = owner.AccountId, ReportingOrganizationId = owner.OrganizationId,
        });
        await claims.SaveChangesAsync();
        await using (var notifications = NtfDbContext.Create(db))
        await using (var notices = NtfDbContext.ForDelivery(notifications.Database.GetDbConnection(), tenant))
        {
            notices.Add(new InAppNotification
            {
                NotificationId = Guid.NewGuid(), OwnerTenantId = tenant, AccountId = owner.AccountId,
                MembershipId = owner.MembershipId, EventId = Guid.NewGuid(), EventType = "ExternalPaymentRecorded",
                SourceId = request, CreatedAt = DateTimeOffset.UtcNow, SmsState = "Suppressed",
            });
            await notices.SaveChangesAsync();
        }

        // S02-S06: the original five review cases, now with fixed identifiers.
        Guid ownerParty = Guid.Empty;
        Guid ownerAccount = Guid.Empty;
        CaseRecord? active = null;
        foreach (var (number, state, loss, title, role) in new[] { (2, "Draft","Financial","پیش‌نویس", "operator"), (3, "Closed","Financial","مختومه برای بازگشایی", "broker"),
            (4, "Open","Bodily","بررسی جانی در صف بررسی اولیه", "operator"), (5, "Open","Financial","عرضهٔ باز ارزیابی", "assessor"), (6, "Open","Both","ارزیابی فعال و پنل شخصی", "assessor + Owner") })
        {
            var record = Add(number, state, loss, title, role, 1 + number);
            if (state == "Closed")
                cases.Add(new CaseHistory
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, ChangeId = Guid.NewGuid(), ChangeKind = "CaseClosed",
                    BeforeState = "Open", AfterState = "Closed", DecisionReason = "تسویهٔ کامل و تأیید مدارک",
                    ActorAccountId = owner.AccountId, ActingOrganizationId = owner.OrganizationId, OccurredAt = now.AddDays(-1),
                });
            await SaveAsync();
            if (state != "Open" || loss == "Bodily") continue;
            Confirm(record);
            await cases.SaveChangesAsync();
            var offer = Guid.NewGuid();
            asm.Add(new AssessmentOffer
            {
                OwnerTenantId = tenant, CaseId = record.CaseId, OfferId = offer, State = loss == "Both" ? "Accepted" : "Open",
                CreatedByAccountId = owner.AccountId, CreatedAt = DateTimeOffset.UtcNow, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
            });
            await asm.SaveChangesAsync();
            if (loss != "Both") continue;
            active = record;
            asm.Add(new Assignment
            {
                OwnerTenantId = tenant, CaseId = record.CaseId, OfferId = offer, AssignmentId = ReviewDataset.ScenarioAssignment(number),
                State = "Active", AcceptedByAccountId = assessor.AccountId, AcceptedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
            });
            await asm.SaveChangesAsync();
            int position = 0;
            foreach (var personal in new[] { "Owner", "Driver", "Injured" })
            {
                var account = await AccountAsync(personal, personal: true);
                var party = Guid.NewGuid();
                cases.Add(new CaseParty { OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = party, Position = ++position,
                    FullName = "شخص آزمایشی " + position, Side = personal == "Driver" ? "AtFaultParty" : "InjuredParty" });
                cases.Add(new CasePartyRole { OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = party, Role = personal });
                cases.Add(new PersonalCaseGrant
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = party, AccountId = account,
                    GrantId = Guid.NewGuid(), DecisionReference = Guid.NewGuid(), EvidenceId = Guid.NewGuid(),
                    ApprovedByAccountId = reviewer.AccountId, EffectiveFrom = DateTimeOffset.UtcNow.AddDays(-3),
                });
                if (personal == "Owner")
                {
                    ownerParty = party;
                    ownerAccount = account;
                    cases.Add(new Representation
                    {
                        OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = party, RequestId = Guid.NewGuid(),
                        ApplicantId = await AccountAsync("Representative", personal: true), ReviewerId = reviewer.AccountId,
                        DecisionId = Guid.NewGuid(), EvidenceId = Guid.NewGuid(), EvidenceVersionId = Guid.NewGuid(),
                        RequestedAt = Now, ReviewedAt = DateTimeOffset.UtcNow, EffectiveFrom = DateTimeOffset.UtcNow, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
                    });
                }
                await cases.SaveChangesAsync();
            }
        }

        // S06 also asks its Owner for one document, so the personal portal has a response to give.
        var ownerRequest = Guid.NewGuid();
        docs.Add(new DocumentRequest
        {
            OwnerTenantId = tenant, CaseId = active!.CaseId, RequestId = ownerRequest, State = "Open", CreatedAt = now.AddHours(-6),
            CreatedByAccountId = reviewer.AccountId,
        });
        docs.Add(new DocumentRequestItem
        {
            OwnerTenantId = tenant, CaseId = active.CaseId, RequestId = ownerRequest, ItemId = Guid.NewGuid(), Position = 1,
            Description = "تصویر کارت خودرو (پشت و رو)", IsRequired = true, RecipientPartyId = ownerParty,
        });
        await docs.SaveChangesAsync();

        // S07: closed once and reopened with a recorded reason.
        var reopened = Add(7, "Open", "Financial", "بازگشایی‌شده پس از اعتراض", "broker", 40, "SingleVehicle", "سمند");
        Confirm(reopened);
        foreach (var (kind, before, after, reason, day) in new[] { ("CaseClosed", "Open", "Closed", "تسویهٔ اولیه", 20), ("CaseReopened", "Closed", "Open", "اعتراض زیان‌دیده به مبلغ با مدرک تازه", 5) })
            cases.Add(new CaseHistory
            {
                OwnerTenantId = tenant, CaseId = reopened.CaseId, ChangeId = Guid.NewGuid(), ChangeKind = kind, BeforeState = before,
                AfterState = after, DecisionReason = reason, ActorAccountId = owner.AccountId, ActingOrganizationId = owner.OrganizationId,
                OccurredAt = now.AddDays(-day),
            });

        // S08: photos, a scanned policy and an open document request with two items.
        var documents = Add(8, "Open", "Financial", "تصاویر خسارت و درخواست مدرک باز", "operator", 3, "TwoVehicle", "شاهین", "پژو پارس");
        Confirm(documents);
        var driver = Party(documents, 1, "مالک زیان‌دیدهٔ نمونه", "InjuredParty", 1, "Driver", "Owner");
        Party(documents, 2, "رانندهٔ مقصر نمونه", "AtFaultParty", 2, "Driver");
        foreach (var (sample, display) in new[] { ("damage-front.jpg", "جلو-خودرو.jpg"), ("damage-side.jpg", "بدنهٔ-راست.jpg"), ("damage-rear.jpg", "عقب-خودرو.jpg") })
            File(documents, sample, "image/jpeg", display);
        File(documents, "policy-scan.png", "image/png", "بیمه‌نامهٔ-مقصر.png");
        var documentRequest = Guid.NewGuid();
        docs.Add(new DocumentRequest
        {
            OwnerTenantId = tenant, CaseId = documents.CaseId, RequestId = documentRequest, State = "Open", CreatedAt = now.AddHours(-20),
            CreatedByAccountId = reviewer.AccountId,
        });
        foreach (var (position, text, party) in new[] { (1, "گواهینامهٔ رانندهٔ زیان‌دیده", (Guid?)driver), (2, "کروکی پلیس راهور", (Guid?)null) })
            docs.Add(new DocumentRequestItem
            {
                OwnerTenantId = tenant, CaseId = documents.CaseId, RequestId = documentRequest, ItemId = Guid.NewGuid(), Position = position,
                Description = text, IsRequired = true, RecipientPartyId = party,
            });
        await SaveAsync();

        // S09: a submitted report with a damage item and its photo, waiting for the broker's decision.
        var reported = Add(9, "Open", "Financial", "گزارش ارسال‌شده منتظر تأیید کارگزار", "broker", 6, "SingleVehicle", "کوییک");
        Confirm(reported);
        await SaveAsync();
        var reportedOffer = Guid.NewGuid();
        var reportedAssignment = ReviewDataset.ScenarioAssignment(9);
        asm.Add(new AssessmentOffer
        {
            OwnerTenantId = tenant, CaseId = reported.CaseId, OfferId = reportedOffer, State = "Accepted", CreatedAt = now.AddDays(-4),
            CreatedByAccountId = owner.AccountId, ExpiresAt = now.AddDays(-3),
        });
        asm.Add(new Assignment
        {
            OwnerTenantId = tenant, CaseId = reported.CaseId, OfferId = reportedOffer, AssignmentId = reportedAssignment, State = "Submitted",
            ProgressState = "InProgress", AcceptedByAccountId = assessor.AccountId, AcceptedAt = now.AddDays(-4), UpdatedAt = now.AddHours(-8),
        });
        await asm.SaveChangesAsync();
        var photo = File(reported, "damage-front.jpg", "image/jpeg", "گلگیر-جلو.jpg", reportedAssignment);
        await SaveAsync();
        asm.Add(new ReportVersion
        {
            OwnerTenantId = tenant, CaseId = reported.CaseId, AssignmentId = reportedAssignment, VersionNumber = 1, State = "Submitted",
            EstimatedFinancialAmountRials = 186_500_000, Notes = "تعویض سپر جلو و صافکاری گلگیر راست؛ برآورد ساختگی.",
            DamageItemsJson = System.Text.Json.JsonSerializer.Serialize(new[]
            {
                new { VehiclePosition = 1, Description = "سپر جلو شکسته، گلگیر راست فرورفته", AttachmentIds = new[] { photo.Document } },
            }),
            CreatedAt = now.AddDays(-2), SubmittedAt = now.AddHours(-8), SubmittedByAccountId = assessor.AccountId,
        });
        asm.Add(new ReportAttachment
        {
            OwnerTenantId = tenant, CaseId = reported.CaseId, AssignmentId = reportedAssignment, VersionNumber = 1,
            DocumentId = photo.Document, DocumentVersionId = photo.Version,
        });
        await asm.SaveChangesAsync();

        // S10-S12: claims at the insurer: correction requested, final rejection and under review.
        foreach (var (number, outcome, label, reason) in new[]
        {
            (10, "RequiresCorrection", "درخواست اصلاح از بیمه‌گر", "شمارهٔ بیمه‌نامه در فرم با پیوست فرق دارد."),
            (11, "FinalRejection", "رد نهایی بیمه‌گر", "پوشش بیمه‌نامه در تاریخ حادثه معتبر نبوده است."),
            (12, "UnderReview", "در حال رسیدگی بیمه‌گر", ""),
        })
        {
            var record = Add(number, "Open", "Financial", label, "broker + claims", 8 + number, "TwoVehicle", "رانا", "ساینا");
            Confirm(record);
            Party(record, 1, "مالک زیان‌دیدهٔ نمونه", "InjuredParty", 1, "Driver", "Owner");
            var evidence = File(record, "payment-receipt.pdf", "application/pdf", "گواهی-پوشش.pdf");
            await SaveAsync();
            var tenantCase = data.A with { CaseId = record.CaseId, DocumentId = evidence.Document, FileId = Guid.Empty };
            var claim = Guid.NewGuid();
            var sent = await SqlClaimReviewCycleTests.SeedClaimAsync(db, tenantCase, insurer, relation, claim);
            claims.Add(new ClaimReviewEvent
            {
                OwnerTenantId = tenant, ReferralId = sent, Sequence = 1, Outcome = "UnderReview", ActorAccountId = sender.AccountId,
                OccurredAt = now.AddDays(-2),
            });
            if (outcome != "UnderReview")
                claims.Add(new ClaimReviewEvent
                {
                    OwnerTenantId = tenant, ReferralId = sent, Sequence = 2, Outcome = outcome, Reason = reason,
                    ActorAccountId = sender.AccountId, OccurredAt = now.AddDays(-1),
                });
            await claims.SaveChangesAsync();
            await data.ExecuteAsync($"UPDATE dbo.Clm_ClaimRequest SET State = '{outcome}' WHERE RequestId = @id", claim);
        }

        // S13-S15: duplicate of S08, cancelled and waiting for destination review.
        var duplicate = Add(13, "Duplicate", "Financial", "تکراری از سناریوی ۸", "broker", 2, "TwoVehicle", "شاهین", "پژو پارس");
        cases.Add(new CaseDuplicate
        {
            OwnerTenantId = tenant, CaseId = duplicate.CaseId, OriginalCaseId = documents.CaseId, Reason = "همان حادثه دو بار ثبت شده بود.",
            DecidedAt = now.AddHours(-30), DecidedByAccountId = owner.AccountId,
        });
        Add(14, "Cancelled", "Financial", "لغوشده به درخواست زیان‌دیده", "broker", 15);
        Add(15, "DestinationReview", "Financial", "در انتظار بررسی مقصد", "broker", 1);

        // S16: complete two-vehicle details for the detail tabs and the initial review queue.
        var full = Add(16, "Open", "Both", "دو خودرویی با طرفین، بیمه‌نامه و تصاویر کامل", "operator", 1, "TwoVehicle", "آریزو ۵", "وانت نیسان");
        Party(full, 1, "مالک زیان‌دیدهٔ نمونه", "InjuredParty", 1, "Driver", "Owner");
        Party(full, 2, "مصدوم نمونه", "InjuredParty", null, "Injured");
        Party(full, 3, "رانندهٔ مقصر نمونه", "AtFaultParty", 2, "Driver");
        foreach (var (side, coverage, number) in new[] { ("AtFaultParty", "ThirdParty", "SYN-S16-3P"), ("InjuredParty", "Body", "SYN-S16-BD") })
            cases.Add(new CaseInsurancePolicy
            {
                OwnerTenantId = tenant, CaseId = full.CaseId, Side = side, Coverage = coverage, InsurerName = ReviewDataset.InsurerNames[side == "AtFaultParty" ? 0 : 1],
                PolicyNumber = number, ValidFrom = DateOnly.FromDateTime(now.AddDays(-90).UtcDateTime), ValidTo = DateOnly.FromDateTime(now.AddDays(275).UtcDateTime),
            });
        File(full, "damage-side.jpg", "image/jpeg", "بدنه-خودروی-اول.jpg");
        File(full, "damage-rear.jpg", "image/jpeg", "عقب-خودروی-دوم.jpg");
        await SaveAsync();

        // S17: a saved draft with its estimate, one damage item and its photo: the report is ready to be sent.
        var drafted = Add(17, "Open", "Financial", "پیش‌نویس گزارش ذخیره‌شده، آمادهٔ ارسال", "assessor", 7, "SingleVehicle", "شاهین");
        Confirm(drafted);
        await SaveAsync();
        var draftedOffer = Guid.NewGuid();
        var draftedAssignment = ReviewDataset.ScenarioAssignment(17);
        asm.Add(new AssessmentOffer
        {
            OwnerTenantId = tenant, CaseId = drafted.CaseId, OfferId = draftedOffer, State = "Accepted", CreatedAt = now.AddDays(-3),
            CreatedByAccountId = owner.AccountId, ExpiresAt = now.AddDays(-2),
        });
        asm.Add(new Assignment
        {
            OwnerTenantId = tenant, CaseId = drafted.CaseId, OfferId = draftedOffer, AssignmentId = draftedAssignment, State = "Active",
            ProgressState = "InProgress", AcceptedByAccountId = assessor.AccountId, AcceptedAt = now.AddDays(-3), UpdatedAt = now.AddHours(-2),
        });
        await asm.SaveChangesAsync();
        var draftedPhoto = File(drafted, "damage-rear.jpg", "image/jpeg", "سپر-عقب.jpg", draftedAssignment);
        await SaveAsync();
        asm.Add(new ReportVersion
        {
            OwnerTenantId = tenant, CaseId = drafted.CaseId, AssignmentId = draftedAssignment, VersionNumber = 1, State = "Draft",
            EstimatedFinancialAmountRials = 94_200_000, Notes = "تعویض سپر عقب و رنگ درِ صندوق؛ برآورد ساختگی.",
            DamageItemsJson = System.Text.Json.JsonSerializer.Serialize(new[]
            {
                new { VehiclePosition = 1, Description = "سپر عقب شکسته و درِ صندوق خط‌افتاده", AttachmentIds = new[] { draftedPhoto.Document } },
            }),
            CreatedAt = now.AddHours(-2),
        });
        asm.Add(new ReportAttachment
        {
            OwnerTenantId = tenant, CaseId = drafted.CaseId, AssignmentId = draftedAssignment, VersionNumber = 1, DocumentId = draftedPhoto.Document,
        });
        await asm.SaveChangesAsync();

        // Personal notices for the Owner of S06.
        await using (var personal = NtfDbContext.Create(db))
        await using (var inbox = NtfDbContext.ForDelivery(personal.Database.GetDbConnection(), tenant))
        {
            foreach (var (type, hours) in new[] { ("Case.Registered", 30), ("DocumentRequest.Created", 6) })
                inbox.Add(new InAppNotification
                {
                    NotificationId = Guid.NewGuid(), OwnerTenantId = tenant, AccountId = ownerAccount, EventId = Guid.NewGuid(),
                    EventType = type, SourceId = type == "Case.Registered" ? active.CaseId : ownerRequest,
                    CreatedAt = now.AddHours(-hours), SmsState = "Suppressed",
                });
            await inbox.SaveChangesAsync();
        }

        // Further insurers and brokerages, then the bulk history of the chosen profile.
        Guid[] moreInsurers = [Guid.Parse("1a000000-0000-4000-8000-000000000002"), Guid.Parse("1a000000-0000-4000-8000-000000000003")];
        int organizations = await ReviewDataset.AddOrganizationsAsync(db, profile, owner.OrganizationId, moreInsurers, [Guid.NewGuid(), Guid.NewGuid()]);
        var relations = await org.OrganizationRelationships.AsNoTracking()
            .Where(x => x.BrokerageOrganizationId == owner.OrganizationId).ToListAsync();
        Guid[] insurers = [insurer, .. moreInsurers];
        var ordered = insurers.Select(x => relations.Single(r => r.InsurerOrganizationId == x)).ToArray();
        int fixedCases = index.Count + 1;
        var summary = await ReviewDataset.GenerateAsync(db, profile,
            new ReviewActors(owner, reviewer, assessor, sender, insurer, relation, data.B.Broker),
            insurers, [.. ordered.Select(x => x.OrganizationRelationshipId)], [.. ordered.Select(x => x.ProposalVersionId)], files, fixedCases);

        Console.WriteLine($"DATASET {profile.Name}: {summary.Cases + fixedCases + 1} cases ({fixedCases} fixed in A, 1 draft in B), " +
            $"{summary.Claims} generated claims, {summary.Payments} payments, {summary.Offers} offers, {summary.Assignments} assignments, " +
            $"{summary.Attachments} files ({summary.AttachmentBytes / 1024} KB), {summary.Notifications} notifications, " +
            $"{organizations} extra organizations, generated in {summary.Elapsed.TotalSeconds:F1} s");
        foreach (var (number, role, label) in index)
            Console.WriteLine($"SCENARIO S{number:D2} {role,-16} /cases/{ReviewDataset.Scenario(number)}");
        foreach (var number in new[] { 6, 9, 17 })
            Console.WriteLine($"SCENARIO S{number:D2} assessor         /assessments/{ReviewDataset.ScenarioAssignment(number)}");
    }
}
