using System.Security.Cryptography;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Ntf.Persistence;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Integration.Tests.Review;

/// <summary>How much synthetic history the local review database receives. Larger sizes are opt-in.</summary>
internal sealed record ReviewProfile(string Name, int CasesA, int CasesB, int ExtraBrokerages, int PhotoEvery, int NotificationCap)
{
    internal static readonly ReviewProfile Visual = new("visual", 50, 6, 3, 1, 40);
    internal static readonly ReviewProfile Realistic = new("realistic", 500, 40, 6, 5, 250);
    internal static readonly ReviewProfile Performance = new("performance", 10_000, 500, 18, 50, 2_500);

    internal static ReviewProfile Parse(string name) => name.ToLowerInvariant() switch
    {
        "visual" => Visual,
        "realistic" => Realistic,
        "performance" => Performance,
        _ => throw new ArgumentException("Profile must be visual, realistic or performance."),
    };
}

/// <summary>Who acts in the generated history. Created by VisualReview before the bulk rows.</summary>
internal sealed record ReviewActors(
    Broker Owner, Broker Reviewer, Broker Assessor, Broker ClaimsOperator, Guid Insurer,
    OrganizationRelationship Relation, Broker SecondBroker);

/// <summary>
/// Bulk synthetic history for the review host only. Every row is invented and every identifier is
/// deterministic, so the same case keeps the same address between runs. Nothing here calls an API,
/// a provider or a gate: rows only take states the database rules accept.
/// </summary>
internal static class ReviewDataset
{
    // Fixed scenarios use 5ce0a000-…-0000000000NN; generated cases use ba…/bb… prefixes per tenant.
    internal static Guid Scenario(int number) => Guid.Parse($"5ce0a000-0000-4000-8000-{number:D12}");

    /// <summary>Persian digits, as a registrant types them.</summary>
    internal static string Fa(int number) => string.Concat(number.ToString(System.Globalization.CultureInfo.InvariantCulture).Select(c => (char)('۰' + c - '0')));

    internal static Guid ScenarioAssignment(int number) => Guid.Parse($"5ce0a000-0000-4000-8001-{number:D12}");

    private static Guid Generated(char tenant, int number) =>
        Guid.Parse($"b{tenant}000000-0000-4000-8000-{number:D12}");

    private static readonly string[] FirstNames =
        ["آرش", "مریم", "سارا", "رضا", "نگار", "حمید", "الهام", "کاوه", "شیرین", "بهرام", "نازنین", "امید",
         "فرزانه", "سینا", "پریسا", "مهدی", "لیلا", "بابک", "ژیلا", "کامران", "مینا", "یاسر", "هستی", "پویا"];

    private static readonly string[] LastNames =
        ["نمونه‌زاده", "آزمایشی", "فرضی‌پور", "مثالی", "ساختگی‌نیا", "تمرینی", "الگویی", "نمایشی‌فر",
         "آزمونی", "طرح‌نژاد", "مدل‌زاده", "پیش‌نمونه"];

    private static readonly string[] Cities = ["تهران", "اصفهان", "شیراز", "مشهد", "تبریز", "کرج", "قم", "رشت"];

    private static readonly (decimal Lat, decimal Lng)[] Centers =
        [(35.6892m, 51.3890m), (32.6539m, 51.6660m), (29.5918m, 52.5837m), (36.2605m, 59.6168m),
         (38.0800m, 46.2919m), (35.8400m, 50.9391m), (34.6416m, 50.8746m), (37.2808m, 49.5832m)];

    private static readonly string[] Streets =
        ["خیابان آزمایشی بهار", "بلوار نمونهٔ آزادی", "میدان فرضی ولیعصر", "خیابان تمرینی نارنج", "بزرگراه نمایشی شمال",
         "کوچهٔ ساختگی یاس", "بلوار مثال‌زدنی کوهسار", "خیابان الگو، نبش پارک"];

    private static readonly string[] Vehicles =
        ["پژو ۲۰۶", "پژو پارس", "سمند", "دنا", "تارا", "شاهین", "تیبا", "ساینا", "کوییک", "رانا", "آریزو ۵", "وانت نیسان"];

    internal static readonly string[] InsurerNames = ["بیمه آزمایشی", "بیمه نمونه کوهسار", "بیمه فرضی دریا"];

    private static readonly string[] CorrectionReasons =
        ["تصویر کارت خودرو خوانا نیست.", "برآورد قطعات با گزارش کارشناس هم‌خوان نیست.", "شمارهٔ بیمه‌نامه در فرم با پیوست فرق دارد."];

    private static readonly string[] RejectionReasons =
        ["پوشش بیمه‌نامه در تاریخ حادثه معتبر نبوده است.", "مدارک تکمیلی در مهلت اعلام‌شده ارسال نشد."];

    private static readonly string[] StaffNotices =
        ["ClaimResponseRecorded", "ExternalPaymentRecorded", "Report.Submitted", "ExternalPaymentHeld", "ExternalPaymentReported"];

    internal sealed record Summary(int Cases, int Claims, int Payments, int Offers, int Assignments, int Attachments,
        long AttachmentBytes, int Notifications, int Organizations, TimeSpan Elapsed);

    /// <summary>Synthetic sample files copied next to the review host. Nothing is downloaded.</summary>
    internal static byte[] Sample(string name) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Review", "Samples", name));

    internal static async Task<int> AddOrganizationsAsync(string db, ReviewProfile profile, Guid owner, Guid[] insurers, Guid[] accounts)
    {
        await using var org = OrgDbContext.Create(db);
        await using var iam = IamDbContext.Create(db);
        var now = DateTimeOffset.UtcNow;
        // Further insurers with an approved relationship to brokerage A, so referrals have more than one destination.
        for (int i = 0; i < insurers.Length; i++)
        {
            var account = accounts[i];
            iam.Add(new Account { AccountId = account, AccountStatus = "Active", SecurityGeneration = 1, CreatedAt = SyntheticUnitOfWork.Now });
            await iam.SaveChangesAsync();
            var membership = Guid.NewGuid();
            var relation = new OrganizationRelationship
            {
                OrganizationRelationshipId = Guid.NewGuid(), BrokerageOrganizationId = owner, InsurerOrganizationId = insurers[i],
                ProposalVersionId = Guid.NewGuid(), RelationshipState = "Active", EffectiveFrom = SyntheticUnitOfWork.Now,
            };
            org.AddRange(new Organization
            {
                OrganizationId = insurers[i], OrganizationType = "InsuranceCompany", DisplayName = InsurerNames[i + 1],
                AccessState = "Active", StateEffectiveAt = SyntheticUnitOfWork.Now,
            }, new Membership
            {
                MembershipId = membership, OrganizationId = insurers[i], AccountId = account, MembershipState = "Active",
                EffectiveFrom = SyntheticUnitOfWork.Now,
            }, relation);
            await org.SaveChangesAsync();
            var ownerMembership = await org.Memberships.Where(x => x.OrganizationId == owner).Select(x => x.MembershipId).FirstAsync();
            foreach (var (side, organization, member) in new[] { ("Brokerage", owner, ownerMembership), ("Insurer", insurers[i], membership) })
                org.Add(new RelationshipApproval
                {
                    RelationshipApprovalId = Guid.NewGuid(), RelationshipId = relation.OrganizationRelationshipId,
                    BrokerageOrganizationId = owner, InsurerOrganizationId = insurers[i], ProposalVersionId = relation.ProposalVersionId,
                    ApprovalSide = side, ApproverOrganizationId = organization, ApproverMembershipId = member,
                    ApprovalOutcome = "Approved", DecidedAt = SyntheticUnitOfWork.Now,
                });
            await org.SaveChangesAsync();
        }

        // Brokerages without members fill the platform directory; one of them is suspended.
        string[] names = ["کارگزاری نمونه پارس", "کارگزاری فرضی البرز", "کارگزاری آزمایشی زاگرس", "کارگزاری الگوی خزر",
            "کارگزاری تمرینی سپید", "کارگزاری نمایشی مهر"];
        for (int i = 0; i < profile.ExtraBrokerages; i++)
        {
            var id = Guid.Parse($"0a000000-0000-4000-8000-{i + 1:D12}");
            bool suspended = i == 1;
            org.AddRange(new Organization
            {
                OrganizationId = id, OrganizationType = "Brokerage",
                DisplayName = names[i % names.Length] + (i >= names.Length ? $" {i / names.Length + 1}" : ""),
                AccessState = suspended ? "Suspended" : "Active", SuspensionKind = suspended ? "Commercial" : null,
                StateEffectiveAt = now.AddDays(-30 - i),
            }, new BrokerageTenant { TenantId = Guid.NewGuid(), OrganizationId = id, EstablishedAt = now.AddDays(-400 + i) });
        }
        await org.SaveChangesAsync();
        return insurers.Length + profile.ExtraBrokerages;
    }

    internal static async Task<Summary> GenerateAsync(string db, ReviewProfile profile, ReviewActors actors,
        Guid[] insurers, Guid[] relationIds, Guid[] proposalIds, string fileRoot, int fixedCases)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        var totals = new Counter();
        await GenerateTenantAsync(db, 'a', actors.Owner, profile, Math.Max(0, profile.CasesA - fixedCases), actors, insurers,
            relationIds, proposalIds, fileRoot, totals, primary: true);
        await GenerateTenantAsync(db, 'b', actors.SecondBroker, profile, profile.CasesB, actors, insurers, relationIds,
            proposalIds, fileRoot, totals, primary: false);
        return new(totals.Cases, totals.Claims, totals.Payments, totals.Offers, totals.Assignments, totals.Attachments,
            totals.Bytes, totals.Notifications, 0, started.Elapsed);
    }

    private sealed class Counter
    {
        public int Cases, Claims, Payments, Offers, Assignments, Attachments, Notifications;
        public long Bytes;
    }

    private static async Task GenerateTenantAsync(string db, char letter, Broker owner, ReviewProfile profile, int count,
        ReviewActors actors, Guid[] insurers, Guid[] relationIds, Guid[] proposalIds, string fileRoot, Counter totals, bool primary)
    {
        if (count == 0) return;
        var tenant = owner.TenantId;
        var scope = TestTenant.For(tenant);
        var random = new Random(letter == 'a' ? 20261222 : 20261223);
        var now = DateTimeOffset.UtcNow;
        byte[] receipt = Sample("payment-receipt.pdf");
        byte[][] photos = [Sample("damage-front.jpg"), Sample("damage-side.jpg"), Sample("damage-rear.jpg")];
        int notificationBudget = primary ? profile.NotificationCap : profile.NotificationCap / 10;
        // Each notice names the source its policy re-checks on read: a claim request, an assignment or an offer.
        var responded = new List<Guid>();
        var accepted = new List<Guid>();
        var submittedAssignments = new List<Guid>();
        var openOffers = new List<Guid>();
        const int Batch = 250;

        for (int start = 0; start < count; start += Batch)
        {
            await using var cases = CaseDbContext.Create(db, scope);
            await using var docs = DocDbContext.Create(db, scope);
            await using var asm = AsmDbContext.Create(db, scope);
            await using var clm = ClmDbContext.Create(db, scope);
            var pendingDocuments = new List<(Document Document, Guid Version)>();
            var deferred = new List<Action>();

            (Guid Document, Guid Version) AddFile(CaseRecord record, byte[] content, string mediaType, string name, DateTimeOffset at,
                Guid? assignment = null)
            {
                var fileId = Guid.NewGuid();
                var storage = $"{tenant:N}/{fileId:N}";
                var path = Path.Combine(fileRoot, $"{tenant:N}", $"{fileId:N}");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, content);
                var document = new Document
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, DocumentId = Guid.NewGuid(), DocumentCategory = "CaseAttachment",
                    SourceAssignmentId = assignment, CreatedAt = at,
                };
                var version = Guid.NewGuid();
                docs.AddRange(new FileObject
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, FileId = fileId, StorageRef = storage, ByteLength = content.Length,
                    ValidatedMediaType = mediaType, ContentSha256 = SHA256.HashData(content),
                    InspectionEvidenceRef = "dev-scanner:not-a-real-scan", AvailabilityState = "Available", CreatedAt = at,
                }, document, new DocumentVersion
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, DocumentId = document.DocumentId, VersionId = version, FileId = fileId,
                    VersionDisposition = "Current", DisplayName = name, CreatedByAccountId = owner.AccountId, CreatedAt = at,
                });
                pendingDocuments.Add((document, version));
                totals.Attachments++;
                totals.Bytes += content.Length;
                return (document.DocumentId, version);
            }

            int end = Math.Min(count, start + Batch);
            for (int n = start + 1; n <= end; n++)
            {
                double roll = random.NextDouble();
                string state = roll switch
                {
                    < 0.08 => "Draft", < 0.60 => "Open", < 0.90 => "Closed", < 0.94 => "Cancelled", < 0.97 => "Duplicate",
                    _ => "DestinationReview",
                };
                string loss = random.NextDouble() switch { < 0.70 => "Financial", < 0.80 => "Bodily", _ => "Both" };
                bool two = random.NextDouble() < 0.55;
                int city = random.Next(Cities.Length);
                var created = now.AddMinutes(-random.Next(30, 180 * 24 * 60));
                var occurred = created.AddHours(-random.Next(1, 72));
                var record = new CaseRecord
                {
                    OwnerTenantId = tenant, CaseId = Generated(letter, n), RegistrationRoute = "Dedicated",
                    RegisteringAccountId = owner.AccountId, RegisteringOrganizationId = owner.OrganizationId, State = state,
                    CreatedAt = created, RegisteredAt = state == "Draft" ? null : created.AddMinutes(random.Next(5, 600)),
                    AccidentKind = two ? "TwoVehicle" : "SingleVehicle", LossKind = loss, AccidentOccurredAt = occurred,
                    ManualAddress = $"{Cities[city]}، {Streets[random.Next(Streets.Length)]}، پلاک {Fa(random.Next(1, 240))}",
                    Latitude = decimal.Round(Centers[city].Lat + (decimal)(random.NextDouble() - 0.5) / 20, 6),
                    Longitude = decimal.Round(Centers[city].Lng + (decimal)(random.NextDouble() - 0.5) / 20, 6),
                };
                cases.Add(record);
                totals.Cases++;
                int vehicles = two ? 2 : 1;
                var parties = new List<Guid>();
                for (int v = 1; v <= vehicles; v++)
                {
                    cases.Add(new CaseVehicle
                    {
                        OwnerTenantId = tenant, CaseId = record.CaseId, VehicleId = Guid.NewGuid(), Position = v,
                        VehicleModel = Vehicles[random.Next(Vehicles.Length)],
                    });
                    var vehicleParty = Guid.NewGuid();
                    parties.Add(vehicleParty);
                    cases.Add(new CaseParty
                    {
                        OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = vehicleParty, Position = v, VehiclePosition = v,
                        FullName = $"{FirstNames[random.Next(FirstNames.Length)]} {LastNames[random.Next(LastNames.Length)]}",
                        Side = two ? (v == 1 ? "InjuredParty" : "AtFaultParty") : "InjuredParty",
                    });
                    cases.Add(new CasePartyRole { OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = vehicleParty, Role = "Driver" });
                    if (random.NextDouble() < 0.4)
                        cases.Add(new CasePartyRole { OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = vehicleParty, Role = "Owner" });
                }
                if (loss != "Financial")
                {
                    var injured = Guid.NewGuid();
                    parties.Add(injured);
                    cases.Add(new CaseParty
                    {
                        OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = injured, Position = vehicles + 1,
                        FullName = $"{FirstNames[random.Next(FirstNames.Length)]} {LastNames[random.Next(LastNames.Length)]}",
                        Side = "InjuredParty",
                    });
                    cases.Add(new CasePartyRole { OwnerTenantId = tenant, CaseId = record.CaseId, PartyId = injured, Role = "Injured" });
                }
                if (state == "Draft") continue;

                int insurerIndex = random.Next(insurers.Length);
                cases.Add(new CaseInsurancePolicy
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, Side = two ? "AtFaultParty" : "InjuredParty",
                    Coverage = two ? "ThirdParty" : "Body", InsurerName = InsurerNames[insurerIndex],
                    PolicyNumber = $"SYN-{letter}{n:D6}", ValidFrom = DateOnly.FromDateTime(occurred.AddDays(-random.Next(10, 300)).UtcDateTime),
                    ValidTo = DateOnly.FromDateTime(occurred.AddDays(random.Next(30, 360)).UtcDateTime),
                });
                cases.Add(new CaseHistory
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, ChangeId = Guid.NewGuid(), ChangeKind = "CaseRegistered",
                    BeforeState = "Draft", AfterState = "Open", ActorAccountId = owner.AccountId,
                    ActingOrganizationId = owner.OrganizationId, OccurredAt = record.RegisteredAt!.Value,
                });
                if (state is "Closed")
                    cases.Add(new CaseHistory
                    {
                        OwnerTenantId = tenant, CaseId = record.CaseId, ChangeId = Guid.NewGuid(), ChangeKind = "CaseClosed",
                        BeforeState = "Open", AfterState = "Closed", DecisionReason = "تسویه و تکمیل مدارک",
                        ActorAccountId = owner.AccountId, ActingOrganizationId = owner.OrganizationId,
                        OccurredAt = record.RegisteredAt.Value.AddDays(random.Next(3, 40)),
                    });
                if (state == "Duplicate" && n > 1)
                    cases.Add(new CaseDuplicate
                    {
                        OwnerTenantId = tenant, CaseId = record.CaseId, OriginalCaseId = Generated(letter, n - 1),
                        Reason = "همان حادثه با شمارهٔ پلاک و زمان یکسان دوباره ثبت شده بود.",
                        DecidedAt = record.RegisteredAt.Value.AddHours(6), DecidedByAccountId = owner.AccountId,
                    });
                if (state is not ("Open" or "Closed")) continue;

                bool confirmed = state == "Closed" || random.NextDouble() < 0.7;
                if (confirmed)
                    cases.Add(new CaseReview
                    {
                        OwnerTenantId = tenant, CaseId = record.CaseId, ConfirmedAt = record.RegisteredAt.Value.AddHours(random.Next(1, 48)),
                        ConfirmedByAccountId = primary ? actors.Reviewer.AccountId : owner.AccountId,
                    });
                if (n % profile.PhotoEvery == 0)
                    for (int p = 0; p < (profile.PhotoEvery == 1 ? 2 : 1); p++)
                        AddFile(record, photos[(n + p) % photos.Length], "image/jpeg", $"تصویر-خسارت-{p + 1}.jpg", record.RegisteredAt.Value);
                if (!confirmed || loss == "Bodily") continue;
                // Brokerage B has no assessor member: it only shows waiting offers.
                if (!primary && (state == "Closed" || random.NextDouble() < 0.6)) continue;

                // Assessment: open offer, active or finished assignment with a report.
                double stage = !primary ? 0 : state == "Closed" ? 0.9 : random.NextDouble();
                var offer = Guid.NewGuid();
                var offeredAt = record.RegisteredAt.Value.AddHours(random.Next(2, 72));
                if (stage < 0.25)
                {
                    asm.Add(new AssessmentOffer
                    {
                        OwnerTenantId = tenant, CaseId = record.CaseId, OfferId = offer, State = "Open", CreatedAt = now.AddHours(-random.Next(1, 20)),
                        CreatedByAccountId = owner.AccountId, ExpiresAt = now.AddHours(random.Next(4, 24)),
                    });
                    totals.Offers++;
                    openOffers.Add(offer);
                    continue;
                }
                asm.Add(new AssessmentOffer
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, OfferId = offer, State = "Accepted", CreatedAt = offeredAt,
                    CreatedByAccountId = owner.AccountId, ExpiresAt = offeredAt.AddDays(1),
                });
                totals.Offers++;
                var assignment = Guid.NewGuid();
                var assessor = primary ? actors.Assessor.AccountId : owner.AccountId;
                bool finished = stage >= 0.55;
                bool submitted = stage is >= 0.45 and < 0.55;
                asm.Add(new Assignment
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, OfferId = offer, AssignmentId = assignment,
                    State = finished ? "Completed" : submitted ? "Submitted" : "Active",
                    ProgressState = finished || submitted ? "InProgress" : random.NextDouble() switch { < 0.4 => "Assigned", < 0.8 => "InProgress", _ => "AwaitingDocuments" },
                    AcceptedByAccountId = assessor, AcceptedAt = offeredAt.AddHours(2), UpdatedAt = offeredAt.AddDays(2),
                });
                totals.Assignments++;
                if (submitted) submittedAssignments.Add(assignment);
                long estimate = random.Next(18, 900) * 1_000_000L;
                if (finished || submitted)
                    asm.Add(new ReportVersion
                    {
                        OwnerTenantId = tenant, CaseId = record.CaseId, AssignmentId = assignment, VersionNumber = 1,
                        State = finished ? "Approved" : "Submitted", EstimatedFinancialAmountRials = estimate,
                        Notes = "برآورد کارشناس بر اساس بازدید حضوری و تصاویر ساختگی.", CreatedAt = offeredAt.AddDays(1),
                        SubmittedAt = offeredAt.AddDays(2), SubmittedByAccountId = assessor,
                        ReviewedAt = finished ? offeredAt.AddDays(3) : null, ReviewedByAccountId = finished ? owner.AccountId : null,
                    });
                if (!finished || loss == "Bodily") continue;

                // Claim referral to one of the insurers, then its insurer review and, when accepted, payments.
                var evidence = AddFile(record, receipt, "application/pdf", "گواهی-پوشش.pdf", offeredAt.AddDays(3));
                var request = Guid.NewGuid();
                var submittedAt = offeredAt.AddDays(4);
                double outcome = random.NextDouble();
                string requestState = outcome switch
                {
                    < 0.18 => "Submitted", < 0.36 => "UnderReview", < 0.82 => "Accepted", < 0.90 => "RequiresCorrection",
                    < 0.96 => "CorrectableRejection", _ => "FinalRejection",
                };
                if (state == "Closed") requestState = "Accepted";
                int destination = primary && random.NextDouble() < 0.7 ? 0 : random.Next(insurers.Length);
                var referral = Guid.NewGuid();
                var party = parties[0];
                clm.AddRange(new ClaimRequest
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, RequestId = request, State = requestState,
                    CreatedAt = submittedAt.AddHours(-3), UpdatedAt = submittedAt.AddDays(requestState == "Submitted" ? 0 : 2),
                }, new ClaimVersion
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, RequestId = request, VersionNumber = 1, ClaimKind = "Financial",
                    InsurerOrganizationId = insurers[destination], RecipientPartyId = party, AssessmentAssignmentId = assignment,
                    AssessmentReportVersion = 1,
                });
                totals.Claims++;
                clm.Add(new ClaimReferral
                {
                    OwnerTenantId = tenant, CaseId = record.CaseId, RequestId = request, ReferralId = referral, ClaimVersionNumber = 1,
                    InsurerOrganizationId = insurers[destination], RelationshipId = relationIds[destination],
                    RelationshipProposalVersionId = proposalIds[destination], CoverageEvidenceDocumentId = evidence.Document,
                    CoverageEvidenceVersionId = evidence.Version, SubmittedAt = submittedAt,
                });
                if (requestState == "Submitted") continue;
                if (requestState is not "UnderReview") responded.Add(request);
                if (requestState == "Accepted") accepted.Add(request);
                var reviewer = destination == 0 ? actors.ClaimsOperator.AccountId : owner.AccountId;
                deferred.Add(() => clm.Add(new ClaimReviewEvent
                {
                    OwnerTenantId = tenant, ReferralId = referral, Sequence = 1, Outcome = "UnderReview", ActorAccountId = reviewer,
                    OccurredAt = submittedAt.AddHours(5),
                }));
                if (requestState == "UnderReview") continue;
                deferred.Add(() => clm.Add(new ClaimReviewEvent
                {
                    OwnerTenantId = tenant, ReferralId = referral, Sequence = 2, Outcome = requestState, ActorAccountId = reviewer,
                    Reason = requestState switch
                    {
                        "Accepted" => null,
                        "FinalRejection" or "CorrectableRejection" => RejectionReasons[random.Next(RejectionReasons.Length)],
                        _ => CorrectionReasons[random.Next(CorrectionReasons.Length)],
                    },
                    OccurredAt = submittedAt.AddDays(2),
                }));
                if (requestState != "Accepted") continue;
                decimal approved = Math.Round(estimate * (decimal)(0.7 + random.NextDouble() * 0.3) / 10_000m) * 10_000m;
                deferred.Add(() =>
                {
                    clm.AmountDecisions.Add(new ClaimAmountDecision
                    {
                        OwnerTenantId = tenant, CaseId = record.CaseId, RequestId = request, VersionNumber = 1, ClaimVersionNumber = 1,
                        AmountRials = approved, RecordedAt = submittedAt.AddDays(2), RecordedByAccountId = owner.AccountId,
                    });
                    int parts = state == "Closed" ? 1 : random.Next(0, 3);
                    for (int k = 0; k < parts; k++)
                    {
                        var payment = Guid.NewGuid();
                        clm.Payments.Add(new ClaimPayment
                        {
                            OwnerTenantId = tenant, CaseId = record.CaseId, RequestId = request, PaymentId = payment,
                            PayerOrganizationId = insurers[destination], RecordingOrganizationId = owner.OrganizationId,
                        });
                        clm.PaymentVersions.Add(new ClaimPaymentVersion
                        {
                            OwnerTenantId = tenant, CaseId = record.CaseId, RequestId = request, PaymentId = payment, VersionNumber = 1,
                            AmountDecisionVersionNumber = 1, AmountRials = parts == 1 ? approved : Math.Round(approved / 2 / 10_000m) * 10_000m,
                            State = "Valid", PaymentDate = DateOnly.FromDateTime(submittedAt.AddDays(5 + k).UtcDateTime),
                            RecipientPartyId = party, ReceiptDocumentId = evidence.Document, ReceiptVersionId = evidence.Version,
                            RecordedByAccountId = owner.AccountId, RecordedAt = submittedAt.AddDays(5 + k),
                        });
                        totals.Payments++;
                    }
                });
            }

            await cases.SaveChangesAsync();
            await docs.SaveChangesAsync();
            foreach (var (document, version) in pendingDocuments) document.CurrentVersionId = version;
            await docs.SaveChangesAsync();
            await asm.SaveChangesAsync();
            await clm.SaveChangesAsync();
            foreach (var step in deferred) step();
            await clm.SaveChangesAsync();
        }

        // Notifications for the brokerage owner and the assessor, newest first, part of them already read.
        await using var notifications = NtfDbContext.Create(db);
        await using var notices = NtfDbContext.ForDelivery(notifications.Database.GetDbConnection(), tenant);
        for (int i = 0; i < notificationBudget; i++)
        {
            bool assessorNotice = primary && i % 5 == 4;
            string type = assessorNotice ? "AssessmentOffer.Created" : StaffNotices[i % StaffNotices.Length];
            var sources = type switch
            {
                "AssessmentOffer.Created" => openOffers, "Report.Submitted" => submittedAssignments,
                "ClaimResponseRecorded" => responded, _ => accepted,
            };
            if (sources.Count == 0) continue;
            var at = now.AddMinutes(-random.Next(5, 60 * 24 * 30));
            notices.Add(new InAppNotification
            {
                NotificationId = Guid.NewGuid(), OwnerTenantId = tenant,
                AccountId = assessorNotice ? actors.Assessor.AccountId : owner.AccountId,
                MembershipId = assessorNotice ? actors.Assessor.MembershipId : owner.MembershipId, EventId = Guid.NewGuid(),
                EventType = type, SourceId = sources[random.Next(sources.Count)], CreatedAt = at,
                ReadAt = random.NextDouble() < 0.6 ? at.AddMinutes(random.Next(1, 600)) : null, SmsState = "Suppressed",
            });
            totals.Notifications++;
        }
        await notices.SaveChangesAsync();
    }
}
