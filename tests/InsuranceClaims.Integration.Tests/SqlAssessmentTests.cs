using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Doc.Files;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Modules.Org.Persistence.Migrations;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Assessment offers, assignments and reports on the real database.</summary>
[Collection(SqlSchemaCollection.Name)]
public sealed partial class SqlAssessmentTests(SqlSchemaFixture schema)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DeclineIsPrivateAndCannotBeReversedByAcceptingTheSameOffer()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);
        // The document request endpoint requires a known financial loss, even for an active assignment.
        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET LossKind = 'Financial' WHERE CaseId = @id", caseId);
        using var broker = await s.BrokerAsync(s.Data.A);
        var declining = await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor);
        var accepting = await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor);
        using var assessor = await s.SignedInAsync(declining);
        using var other = await s.SignedInAsync(accepting);
        using var outsider = await s.SignedInAsync(await s.AddMemberAsync(s.Data.B, RoleTypes.Assessor));
        Guid offer = await OfferAsync(broker, caseId);
        var item = Assert.Single(await ItemsAsync(assessor, "/api/assessment-offers/mine"));
        string tag = $"\"{item.GetProperty("version").GetString()}\"";
        string path = $"/api/assessment-offers/{offer}/decline";
        string key = NewKey();
        using var missing = await assessor.PostWithKeyAsync(path, new { }, key);
        Assert.Equal(HttpStatusCode.PreconditionRequired, missing.StatusCode);
        assessor.DefaultRequestHeaders.IfMatch.Add(new EntityTagHeaderValue(tag));
        using var declined = await assessor.PostWithKeyAsync(path, new { }, key);
        using var replay = await assessor.PostWithKeyAsync(path, new { }, key);
        Assert.Equal(HttpStatusCode.OK, declined.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
        assessor.DefaultRequestHeaders.IfMatch.Clear();
        Assert.Empty(await ItemsAsync(assessor, "/api/assessment-offers/mine"));
        var visible = Assert.Single(await ItemsAsync(other, "/api/assessment-offers/mine"));
        Assert.Equal(offer, visible.GetProperty("offerId").GetGuid());
        Assert.Equal("Financial", visible.GetProperty("case").GetProperty("lossKind").GetString());
        Assert.Equal(item.GetProperty("version").GetString(), visible.GetProperty("version").GetString());
        Assert.False(visible.TryGetProperty("declined", out _));
        outsider.DefaultRequestHeaders.IfMatch.Add(new EntityTagHeaderValue(tag));
        using var foreign = await outsider.PostWithKeyAsync(path, new { }, key);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var blocked = await assessor.PostWithKeyAsync(Accept(offer), new { }, NewKey());
        await AssertProblemAsync(blocked, HttpStatusCode.Conflict, "offer_not_open");
        using var accepted = await other.PostWithKeyAsync(Accept(offer), new { }, NewKey());
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        Guid id = (await ReadBodyAsync(accepted)).GetProperty("assignmentId").GetGuid();
        await using var asm = s.Asm(s.Data.A);
        var decision = await asm.Declines.SingleAsync(x => x.CaseId == caseId && x.OfferId == offer, Cancel);
        Assert.Equal(declining.AccountId, decision.AccountId);
        var assignment = await asm.Assignments.SingleAsync(x => x.AssignmentId == id, Cancel);
        Assert.Equal(offer, assignment.OfferId);
        Assert.Equal(accepting.AccountId, assignment.AcceptedByAccountId);
        Assert.Equal("Active", assignment.State);
        string requests = $"/api/assignments/{id}/document-requests";
        using var denied = await assessor.GetAsync(requests, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        using var context = await other.GetAsync(requests, Cancel);
        Assert.Equal(HttpStatusCode.OK, context.StatusCode);
        using var unknown = await other.PostWithKeyAsync(requests, new
        {
            items = new[] { new { description = "Synthetic", recipientPartyId = Guid.NewGuid() } },
        }, NewKey());
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        // A missing classification must not disclose the document context, even to the assignee.
        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET LossKind = NULL WHERE CaseId = @id", caseId);
        using var unclassified = await other.GetAsync(requests, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, unclassified.StatusCode);
    }

    [Fact]
    public async Task AssignmentQueueFiltersAndPagesWithinTheCurrentAssessor()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        Guid firstCase = await s.AddReviewedCaseAsync(s.Data.A);
        Guid secondCase = await s.AddReviewedCaseAsync(s.Data.A);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        using HttpClient assessor = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));
        using HttpClient other = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));
        using HttpResponseMessage first = await assessor.PostWithKeyAsync(Accept(await OfferAsync(broker, firstCase)), new { }, NewKey());
        using HttpResponseMessage second = await assessor.PostWithKeyAsync(Accept(await OfferAsync(broker, secondCase)), new { }, NewKey());
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);

        const string Queue = "/api/assignments/mine?state=Active&limit=1";
        using HttpResponseMessage firstPage = await assessor.GetAsync(Queue, Cancel);
        var firstBody = await ReadBodyAsync(firstPage);
        int nextOffset = firstBody.GetProperty("nextOffset").GetInt32();
        using HttpResponseMessage secondPage = await assessor.GetAsync($"{Queue}&offset={nextOffset}", Cancel);
        var secondBody = await ReadBodyAsync(secondPage);
        Assert.False(secondBody.TryGetProperty("nextOffset", out _));
        Assert.NotEqual(
            Assert.Single(firstBody.GetProperty("items").EnumerateArray()).GetProperty("assignmentId").GetGuid(),
            Assert.Single(secondBody.GetProperty("items").EnumerateArray()).GetProperty("assignmentId").GetGuid());
        Assert.Empty(await ItemsAsync(other, Queue));
        Assert.Empty(await ItemsAsync(assessor, "/api/assignments/mine?state=Completed"));
    }

    [Fact]
    public async Task FinancialWorkflowDoesNotAcceptAnOnlyBodilyCase()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        using HttpClient assessor = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));
        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET LossKind = 'Bodily' WHERE CaseId = @id", caseId);
        using var unqualified = await assessor.GetAsync($"/api/cases/{caseId}/bodily-assessment/Offer", Cancel);
        await AssertProblemAsync(unqualified, HttpStatusCode.Conflict, "bodily_assessment_unavailable");
        using HttpResponseMessage blockedOffer = await broker.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        await AssertProblemAsync(blockedOffer, HttpStatusCode.Conflict, "bodily_assessment_unavailable");

        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET LossKind = 'Both' WHERE CaseId = @id", caseId);
        Guid offerId = await OfferAsync(broker, caseId);
        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET LossKind = 'Bodily' WHERE CaseId = @id", caseId);
        using HttpResponseMessage blockedAcceptance = await assessor.PostWithKeyAsync(Accept(offerId), new { }, NewKey());
        await AssertProblemAsync(blockedAcceptance, HttpStatusCode.Conflict, "bodily_assessment_unavailable");

        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET LossKind = 'Both' WHERE CaseId = @id", caseId);
        using HttpResponseMessage accepted = await assessor.PostWithKeyAsync(Accept(offerId), new { }, NewKey());
        Guid assignmentId = (await ReadBodyAsync(accepted)).GetProperty("assignmentId").GetGuid();
        using HttpResponseMessage saved = await assessor.PutIfMatchAsync(Report(assignmentId), Draft(1000), accepted.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET LossKind = 'Bodily' WHERE CaseId = @id", caseId);
        using HttpResponseMessage blockedSubmission = await assessor.PostIfMatchAsync(Report(assignmentId) + "/submit", saved.Headers.ETag!.Tag);
        await AssertProblemAsync(blockedSubmission, HttpStatusCode.Conflict, "bodily_assessment_unavailable");
    }

    [Fact]
    public async Task BrokerResolvesSubmittedRound_WithoutRewritingItsReport()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.Broker, TenantOperations.ResolveAssessmentRounds);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        using HttpClient outsider = await s.BrokerAsync(s.Data.B);
        using HttpClient assessor = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));

        Guid offerId = await OfferAsync(broker, caseId);
        using HttpResponseMessage accepted = await assessor.PostWithKeyAsync(Accept(offerId), new { }, NewKey());
        Guid id = (await ReadBodyAsync(accepted)).GetProperty("assignmentId").GetGuid();
        using HttpResponseMessage saved = await assessor.PutIfMatchAsync(Report(id), Draft(1000), accepted.Headers.ETag!.Tag);
        using HttpResponseMessage submitted = await assessor.PostIfMatchAsync(Report(id) + "/submit", saved.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);

        string path = $"/api/cases/{caseId}/assessment-rounds/{offerId}/resolve";
        var outcome = new { outcome = "Terminated", reason = "Synthetic closure reason" };
        using HttpResponseMessage denied = await assessor.PostWithHeaderIfMatchAsync(path, outcome, submitted.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        await s.Data.GrantRoleAsync(s.Data.B.Broker, RoleTypes.Broker, TenantOperations.ResolveAssessmentRounds);
        using HttpResponseMessage foreign = await outsider.PostWithHeaderIfMatchAsync(path, outcome, submitted.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using HttpResponseMessage stale = await broker.PostWithHeaderIfMatchAsync(path, outcome, saved.Headers.ETag!.Tag);
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");

        using HttpResponseMessage resolved = await broker.PostWithHeaderIfMatchAsync(path, outcome, submitted.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
        Assert.Equal("Terminated", (await ReadBodyAsync(resolved)).GetProperty("outcome").GetString());
        using HttpResponseMessage approve = await broker.PostIfMatchAsync(
            Report(id) + "/versions/1/approve", resolved.Headers.ETag!.Tag);
        await AssertProblemAsync(approve, HttpStatusCode.Conflict, "report_version_not_submitted");
        await using AsmDbContext asm = s.Asm(s.Data.A);
        Assert.Equal("Submitted", await asm.ReportVersions.Where(x => x.AssignmentId == id)
            .Select(x => x.State).SingleAsync(Cancel));
        Assert.Equal("Revoked", await asm.Assignments.Where(x => x.AssignmentId == id)
            .Select(x => x.State).SingleAsync(Cancel));
        Assert.Contains("Assessment.Resolve", await s.ActionsAsync(s.Data.A.Broker.AccountId));
        Assert.NotEqual(offerId, await OfferAsync(broker, caseId));
    }

    [Fact]
    public async Task OnlyTheAssignedAssessorCanRecordProgressAndSubmissionRequiresResuming()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        Member owner = await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor);
        using HttpClient assessor = await s.SignedInAsync(owner);
        using HttpClient other = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));

        Guid offerId = await OfferAsync(broker, caseId);
        using HttpResponseMessage accepted = await assessor.PostWithKeyAsync(Accept(offerId), new { }, NewKey());
        JsonElement assignment = await ReadBodyAsync(accepted);
        Guid id = assignment.GetProperty("assignmentId").GetGuid();
        Assert.Equal("Assigned", assignment.GetProperty("progressState").GetString());
        string path = $"/api/assignments/{id}/progress";
        string acceptedTag = accepted.Headers.ETag!.Tag;

        using HttpResponseMessage unassigned = await other.PutIfMatchAsync(path, new { state = "InProgress" }, acceptedTag);
        Assert.Equal(HttpStatusCode.NotFound, unassigned.StatusCode);

        using HttpResponseMessage started = await assessor.PutIfMatchAsync(path, new { state = "InProgress" }, acceptedTag);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        using HttpResponseMessage stale = await assessor.PutIfMatchAsync(path,
            new { state = "AwaitingDocuments", reason = "Synthetic document missing" }, acceptedTag);
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");

        using HttpResponseMessage saved = await assessor.PutIfMatchAsync(Report(id), Draft(1000), started.Headers.ETag!.Tag);
        string savedTag = saved.Headers.ETag!.Tag;
        using HttpResponseMessage wait = await assessor.PutIfMatchAsync(path,
            new { state = "AwaitingDocuments", reason = "Synthetic document missing" }, savedTag);
        Assert.Equal(HttpStatusCode.OK, wait.StatusCode);
        string waitTag = wait.Headers.ETag!.Tag;
        using HttpResponseMessage blocked = await assessor.PostIfMatchAsync(Report(id) + "/submit", waitTag);
        await AssertProblemAsync(blocked, HttpStatusCode.Conflict, "assessment_waiting_for_documents");
        using HttpResponseMessage unexplained = await assessor.PutIfMatchAsync(path, new { state = "InProgress" }, waitTag);
        Assert.Equal(HttpStatusCode.BadRequest, unexplained.StatusCode);
        using HttpResponseMessage resumed = await assessor.PutIfMatchAsync(path,
            new { state = "InProgress", reason = "Synthetic document reviewed" }, waitTag);
        Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        using HttpResponseMessage submitted = await assessor.PostIfMatchAsync(Report(id) + "/submit", resumed.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);

        await using AsmDbContext asm = s.Asm(s.Data.A);
        var changes = await asm.AssignmentProgressChanges.Where(x => x.AssignmentId == id).ToListAsync(Cancel);
        Assert.Equal(3, changes.Count);
        Assert.All(changes, change => Assert.Equal(owner.AccountId, change.ActorAccountId));
        Assert.Contains(changes, change => change.AfterState == "AwaitingDocuments"
            && change.Reason == "Synthetic document missing");
        Assert.Contains(changes, change => change.BeforeState == "AwaitingDocuments"
            && change.Reason == "Synthetic document reviewed");
        using HttpResponseMessage history = await broker.GetAsync(
            $"/api/cases/{caseId}/assessment/assignments/{id}/progress-history", Cancel);
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        Assert.Equal(3, (await ReadBodyAsync(history)).GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task AFinancialReassessmentKeepsItsApprovedPredecessorAndOfferPrivacy()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.Broker, TenantOperations.OfferReassessment);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);
        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET LossKind = 'Financial' WHERE CaseId = @id", caseId);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        using HttpClient assessor = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));

        using HttpResponseMessage offer = await broker.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        Guid offerId = (await ReadBodyAsync(offer)).GetProperty("offerId").GetGuid();
        using HttpResponseMessage accepted = await assessor.PostWithKeyAsync(Accept(offerId), new { }, NewKey());
        Guid id = (await ReadBodyAsync(accepted)).GetProperty("assignmentId").GetGuid();
        using HttpResponseMessage saved = await assessor.PutIfMatchAsync(Report(id), Draft(1000), accepted.Headers.ETag!.Tag);
        using HttpResponseMessage submitted = await assessor.PostIfMatchAsync(Report(id) + "/submit", saved.Headers.ETag!.Tag);
        using HttpResponseMessage approved = await broker.PostIfMatchAsync(
            Report(id) + "/versions/1/approve", submitted.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        string path = $"/api/cases/{caseId}/financial-reassessment-offers";
        string key = NewKey();
        var body = new { previousAssignmentId = id, previousReportVersion = 1, reason = "Synthetic reason" };
        using HttpResponseMessage created = await broker.PostWithKeyAsync(path, body, key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        JsonElement result = await ReadBodyAsync(created);
        Assert.Equal(id, result.GetProperty("previousReport").GetProperty("assignmentId").GetGuid());

        using HttpResponseMessage replayed = await broker.PostWithKeyAsync(path, body, key);
        Assert.Equal("true", Assert.Single(replayed.Headers.GetValues("Idempotency-Replayed")));
        using HttpResponseMessage changed = await broker.PostWithKeyAsync(path,
            new { previousAssignmentId = id, previousReportVersion = 1, reason = "Different synthetic reason" }, key);
        await AssertProblemAsync(changed, HttpStatusCode.Conflict, "idempotency_conflict");

        JsonElement listed = Assert.Single(await ItemsAsync(assessor, "/api/assessment-offers/mine"));
        Assert.Equal("Financial", listed.GetProperty("reassessmentScope").GetString());
        Assert.False(listed.TryGetProperty("previousReport", out _));
        using HttpResponseMessage next = await assessor.PostWithKeyAsync(
            Accept(result.GetProperty("offerId").GetGuid()), new { }, NewKey());
        Assert.Equal(HttpStatusCode.Created, next.StatusCode);
        JsonElement newAssignment = await ReadBodyAsync(next);
        Assert.NotEqual(id, newAssignment.GetProperty("assignmentId").GetGuid());
        Assert.Equal("Financial", newAssignment.GetProperty("reassessmentScope").GetString());
    }

    [Fact]
    public async Task BrokerCanAssignFinancialReassessmentToADifferentEligibleAssessor()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.Broker,
            TenantOperations.OfferReassessment, TenantOperations.AssignReassessment);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);
        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET LossKind = 'Financial' WHERE CaseId = @id", caseId);
        Member prior = await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor);
        Member successor = await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor);
        Member outsider = await s.AddMemberAsync(s.Data.B, RoleTypes.Assessor);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        using HttpClient assessor = await s.SignedInAsync(prior);
        using HttpClient assigned = await s.SignedInAsync(successor);

        Guid offerId = await OfferAsync(broker, caseId);
        using HttpResponseMessage accepted = await assessor.PostWithKeyAsync(Accept(offerId), new { }, NewKey());
        Guid priorId = (await ReadBodyAsync(accepted)).GetProperty("assignmentId").GetGuid();
        using HttpResponseMessage saved = await assessor.PutIfMatchAsync(
            Report(priorId), Draft(1000), accepted.Headers.ETag!.Tag);
        using HttpResponseMessage submitted = await assessor.PostIfMatchAsync(
            Report(priorId) + "/submit", saved.Headers.ETag!.Tag);
        using HttpResponseMessage approved = await broker.PostIfMatchAsync(
            Report(priorId) + "/versions/1/approve", submitted.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        string path = $"/api/cases/{caseId}/financial-reassessment-assignments";
        using HttpResponseMessage same = await broker.PostWithKeyAsync(path, Input(prior.AccountId), NewKey());
        await AssertProblemAsync(same, HttpStatusCode.Conflict, "different_assessor_required");
        using HttpResponseMessage foreign = await broker.PostWithKeyAsync(path, Input(outsider.AccountId), NewKey());
        await AssertProblemAsync(foreign, HttpStatusCode.Conflict, "assessor_ineligible");

        string key = NewKey();
        var input = Input(successor.AccountId);
        using HttpResponseMessage created = await broker.PostWithKeyAsync(path, input, key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        JsonElement assignment = await ReadBodyAsync(created);
        Guid directId = assignment.GetProperty("assignmentId").GetGuid();
        Assert.Equal(successor.AccountId, assignment.GetProperty("acceptedByAccountId").GetGuid());
        Assert.Equal("Financial", assignment.GetProperty("reassessmentScope").GetString());

        using HttpResponseMessage replay = await broker.PostWithKeyAsync(path, input, key);
        Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
        Assert.Equal(directId, (await ReadBodyAsync(replay)).GetProperty("assignmentId").GetGuid());
        using HttpResponseMessage conflict = await broker.PostWithKeyAsync(path, Input(outsider.AccountId), key);
        await AssertProblemAsync(conflict, HttpStatusCode.Conflict, "idempotency_conflict");
        using HttpResponseMessage competingOffer = await broker.PostWithKeyAsync(
            $"/api/cases/{caseId}/financial-reassessment-offers", input, NewKey());
        await AssertProblemAsync(competingOffer, HttpStatusCode.Conflict, "assignment_active");

        Assert.Empty(await ItemsAsync(assigned, "/api/assessment-offers/mine"));
        Assert.Equal(directId, Assert.Single(await ItemsAsync(assigned, "/api/assignments/mine"))
            .GetProperty("assignmentId").GetGuid());
        using HttpResponseMessage wrongAssessor = await assessor.GetAsync(Report(directId), Cancel);
        await AssertProblemAsync(wrongAssessor, HttpStatusCode.NotFound, "resource_unavailable");
        Assert.Single(await s.ActionsAsync(s.Data.A.Broker.AccountId), x => x == "Assignment.Reassess");

        object Input(Guid assessor) => new
        {
            previousAssignmentId = priorId,
            previousReportVersion = 1,
            reason = "Synthetic reassessment",
            assessorAccountId = assessor,
        };
    }

    [Fact]
    public async Task FromOfferToApproval_WithACorrection_KeepsEveryVersion_AndAuditsEveryStep()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        Member assessor = await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor);
        using HttpClient client = await s.SignedInAsync(assessor);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A, withVehicle: true);

        using HttpResponseMessage offered = await broker.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        Assert.Equal(HttpStatusCode.Created, offered.StatusCode);
        Guid offerId = (await ReadBodyAsync(offered)).GetProperty("offerId").GetGuid();

        JsonElement mine = Assert.Single(await ItemsAsync(client, "/api/assessment-offers/mine"));
        Assert.Equal(offerId, mine.GetProperty("offerId").GetGuid());
        Assert.False(mine.GetProperty("case").TryGetProperty("address", out _));

        string key = NewKey();
        using HttpResponseMessage accepted = await client.PostWithKeyAsync(Accept(offerId), new { }, key);
        using HttpResponseMessage replayed = await client.PostWithKeyAsync(Accept(offerId), new { }, key);
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        Assert.Equal("true", Assert.Single(replayed.Headers.GetValues("Idempotency-Replayed")));
        JsonElement assignment = await ReadBodyAsync(accepted);
        Guid id = assignment.GetProperty("assignmentId").GetGuid();
        Assert.Equal(id, (await ReadBodyAsync(replayed)).GetProperty("assignmentId").GetGuid());
        Assert.True(assignment.GetProperty("case").TryGetProperty("address", out _));

        Guid photo = await UploadedAsync(client, id);
        string first = accepted.Headers.ETag!.Tag;
        using HttpResponseMessage saved = await client.PutIfMatchAsync(
            Report(id), new { estimatedFinancialAmountRials = 1000, notes = "Synthetic note", attachmentIds = new[] { photo },
                damageItems = new[] { new { vehiclePosition = 1, description = "Rear", attachmentIds = new[] { photo } } } }, first);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using HttpResponseMessage stale = await client.PutIfMatchAsync(Report(id), Draft(2000), first);
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");

        // Damage items name a vehicle by its place. The review that must precede every assessment ends the
        // changes of the vehicles, so what stands at that place cannot become another vehicle.
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.Operator, TenantOperations.CorrectCaseRegistration);
        using HttpResponseMessage reviewed = await broker.GetAsync($"/api/cases/{caseId}", Cancel);
        foreach (string resource in new[] { "accident-facts", "registration-facts" })
        {
            using HttpResponseMessage reordered = await broker.PutIfMatchAsync($"/api/cases/{caseId}/{resource}",
                new { vehicles = new[] { new { vehicleModel = "Synthetic other" }, new { vehicleModel = "Synthetic" } } },
                reviewed.Headers.ETag!.Tag);
            await AssertProblemAsync(reordered, HttpStatusCode.Conflict,
                resource == "accident-facts" ? "case_not_draft" : "registration_already_reviewed");
        }

        using HttpResponseMessage submitted = await client.PostIfMatchAsync(
            Report(id) + "/submit", saved.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        await using var doc = DocDbContext.Create(schema.RequireConnectionString(), TestTenant.For(s.Data.A.Broker.TenantId));
        Guid uploadedVersion = await doc.DocumentVersions.Where(x => x.CaseId == caseId && x.DocumentId == photo)
            .Select(x => x.VersionId).SingleAsync(Cancel);
        JsonElement submittedVersion = Assert.Single((await ReadBodyAsync(submitted)).GetProperty("versions").EnumerateArray());
        Assert.False(submittedVersion.TryGetProperty("reviewedByAccountId", out _));
        Assert.Equal(uploadedVersion, Assert.Single(submittedVersion.GetProperty("attachmentVersions").EnumerateArray())
            .GetProperty("documentVersionId").GetGuid());

        // Submitting ends the assessor's access to the case and its files.
        using HttpResponseMessage report = await client.GetAsync(Report(id), Cancel);
        using HttpResponseMessage files = await client.GetAsync(Files(id), Cancel);
        using HttpResponseMessage file = await client.GetAsync($"{Files(id)}/{photo}/content", Cancel);
        await AssertProblemAsync(report, HttpStatusCode.NotFound, "resource_unavailable");
        await AssertProblemAsync(files, HttpStatusCode.NotFound, "resource_unavailable");
        await AssertProblemAsync(file, HttpStatusCode.NotFound, "resource_unavailable");
        Assert.False(Assert.Single(await ItemsAsync(client, "/api/assignments/mine")).TryGetProperty("case", out _));

        using HttpResponseMessage returned = await broker.PostWithHeaderIfMatchAsync(
            Report(id) + "/request-correction", new { reason = "Synthetic: add detail" },
            submitted.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, returned.StatusCode);

        using HttpResponseMessage second = await client.PutIfMatchAsync(
            Report(id), Draft(3000, photo), returned.Headers.ETag!.Tag);
        using HttpResponseMessage again = await client.PostIfMatchAsync(
            Report(id) + "/submit", second.Headers.ETag!.Tag);
        using HttpResponseMessage old = await broker.PostIfMatchAsync(
            Report(id) + "/versions/1/approve", again.Headers.ETag!.Tag);
        await AssertProblemAsync(old, HttpStatusCode.Conflict, "report_version_not_submitted");
        await s.Data.ExecuteAsync("""
            UPDATE f SET AvailabilityState = 'Quarantined'
            FROM dbo.Doc_FileObject f JOIN dbo.Doc_DocumentVersion v
              ON v.OwnerTenantId = f.OwnerTenantId AND v.CaseId = f.CaseId AND v.FileId = f.FileId
            WHERE v.VersionId = @id
            """, uploadedVersion);
        using HttpResponseMessage invalidEvidence = await broker.PostIfMatchAsync(
            Report(id) + "/versions/2/approve", again.Headers.ETag!.Tag);
        await AssertProblemAsync(invalidEvidence, HttpStatusCode.Conflict, "attachment_not_available");
        await s.Data.ExecuteAsync("""
            UPDATE f SET AvailabilityState = 'Available'
            FROM dbo.Doc_FileObject f JOIN dbo.Doc_DocumentVersion v
              ON v.OwnerTenantId = f.OwnerTenantId AND v.CaseId = f.CaseId AND v.FileId = f.FileId
            WHERE v.VersionId = @id
            """, uploadedVersion);
        using HttpResponseMessage approved = await broker.PostIfMatchAsync(
            Report(id) + "/versions/2/approve", again.Headers.ETag.Tag);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        JsonElement view = await ReadAsync(broker, $"/api/cases/{caseId}/assessment");
        JsonElement only = Assert.Single(view.GetProperty("assignments").EnumerateArray().ToArray());
        Assert.Equal("Completed", only.GetProperty("assignment").GetProperty("state").GetString());
        JsonElement[] versions = [.. only.GetProperty("versions").EnumerateArray()];
        Assert.Equal(
            ["CorrectionRequested", "Approved"], versions.Select(x => x.GetProperty("state").GetString()));
        Assert.Equal(1000, versions[0].GetProperty("estimatedFinancialAmountRials").GetInt64());
        Assert.Equal(photo, Assert.Single(versions[0].GetProperty("attachmentIds").EnumerateArray().ToArray()).GetGuid());
        var damage = Assert.Single(versions[0].GetProperty("damageItems").EnumerateArray());
        Assert.Equal("Rear", damage.GetProperty("description").GetString());
        Assert.Equal(photo, Assert.Single(damage.GetProperty("attachmentIds").EnumerateArray()).GetGuid());
        Assert.All(versions, version =>
        {
            Assert.Equal(assessor.AccountId, version.GetProperty("submittedByAccountId").GetGuid());
            Assert.Equal(s.Data.A.Broker.AccountId, version.GetProperty("reviewedByAccountId").GetGuid());
            JsonElement pinned = Assert.Single(version.GetProperty("attachmentVersions").EnumerateArray());
            Assert.Equal(photo, pinned.GetProperty("documentId").GetGuid());
            Assert.Equal(uploadedVersion, pinned.GetProperty("documentVersionId").GetGuid());
        });

        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.Broker, TenantOperations.ManageClaimDrafts);
        using HttpResponseMessage claim = await broker.PostWithKeyAsync($"/api/cases/{caseId}/claims", new { }, NewKey());
        Assert.Equal(HttpStatusCode.Created, claim.StatusCode);
        string claimPath = claim.Headers.Location!.OriginalString;
        string claimTag = claim.Headers.ETag!.Tag;
        using HttpResponseMessage notApproved = await broker.PutIfMatchAsync(claimPath,
            new { claimKind = "Financial", assessmentAssignmentId = id, assessmentReportVersion = 1 }, claimTag);
        await AssertProblemAsync(notApproved, HttpStatusCode.BadRequest, "invalid_request");
        using HttpResponseMessage linked = await broker.PutIfMatchAsync(claimPath,
            new { claimKind = "Financial", assessmentAssignmentId = id, assessmentReportVersion = 2 }, claimTag);
        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        Assert.Equal(2, (await ReadBodyAsync(linked)).GetProperty("assessmentReportVersion").GetInt32());

        using HttpResponseMessage nextRound = await broker.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        await AssertProblemAsync(nextRound, HttpStatusCode.Conflict, "assessment_already_exists");

        string[] byBroker = await s.ActionsAsync(s.Data.A.Broker.AccountId);
        string[] byAssessor = await s.ActionsAsync(assessor.AccountId);
        Assert.Contains("AssessmentOffer.Create", byBroker);
        Assert.Contains("Report.RequestCorrection", byBroker);
        Assert.Contains("Report.Approve", byBroker);
        Assert.Contains("Assessment.ReadReportHistory", byBroker);
        Assert.Contains("AssessmentOffer.Accept", byAssessor);
        Assert.Contains("Report.SaveDraft", byAssessor);
        Assert.Contains("Report.Submit", byAssessor);
    }

    [Fact]
    public async Task AnOffer_NeedsAReviewedCase_AndOnlyOneIsOpen()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        Guid unreviewed = await s.AddOpenCaseAsync(s.Data.A);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);

        using HttpResponseMessage early = await broker.PostWithKeyAsync(Offers(unreviewed), new { }, NewKey());
        using HttpResponseMessage noAssessor = await broker.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        await AssertProblemAsync(noAssessor, HttpStatusCode.Conflict, "no_eligible_assessor");
        await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor);
        using HttpResponseMessage first = await broker.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        using HttpResponseMessage second = await broker.PostWithKeyAsync(Offers(caseId), new { }, NewKey());

        await AssertProblemAsync(early, HttpStatusCode.Conflict, "review_not_confirmed");
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        await AssertProblemAsync(second, HttpStatusCode.Conflict, "offer_already_open");
    }

    [Fact]
    public async Task ActiveAssignmentCannotSaveAfterAssessorEligibilityIsLost()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        Member assessor = await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor);
        using HttpClient client = await s.SignedInAsync(assessor);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);
        Guid offerId = await OfferAsync(broker, caseId);
        using HttpResponseMessage accepted = await client.PostWithKeyAsync(Accept(offerId), new { }, NewKey());
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        Guid assignmentId = (await ReadBodyAsync(accepted)).GetProperty("assignmentId").GetGuid();

        await s.Data.ExecuteAsync("""
            DELETE rolePermission
            FROM dbo.Org_RolePermission rolePermission
            JOIN dbo.Org_Permission permission ON rolePermission.PermissionId = permission.PermissionId
            WHERE rolePermission.OrganizationId = @id AND permission.OperationCode = 'AssessmentOffer.Respond'
            """, assessor.OrganizationId);
        using HttpResponseMessage refused = await client.PutIfMatchAsync(
            Report(assignmentId), Draft(12001), accepted.Headers.ETag!.Tag);
        await AssertProblemAsync(refused, HttpStatusCode.Conflict, "assessor_ineligible");

        JsonElement snapshot = await ReadAsync(broker, $"/api/cases/{caseId}/assessment");
        JsonElement report = Assert.Single(snapshot.GetProperty("assignments").EnumerateArray());
        Assert.Empty(report.GetProperty("versions").EnumerateArray());
        Assert.Equal("Assigned", report.GetProperty("assignment").GetProperty("progressState").GetString());
    }

    [Fact]
    public async Task TwoAcceptancesAtOnce_OneWins_AndTheCaseHasOneActiveAssignment()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        using HttpClient one = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));
        using HttpClient two = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);
        Guid offerId = await OfferAsync(broker, caseId);

        HttpResponseMessage[] answers = await Task.WhenAll(
            one.PostWithKeyAsync(Accept(offerId), new { }, NewKey()),
            two.PostWithKeyAsync(Accept(offerId), new { }, NewKey()));

        HttpResponseMessage lost = Assert.Single(answers, x => x.StatusCode != HttpStatusCode.Created);
        await AssertProblemAsync(lost, HttpStatusCode.Conflict, "offer_not_open");
        using HttpResponseMessage more = await broker.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        await AssertProblemAsync(more, HttpStatusCode.Conflict, "assignment_active");

        await using AsmDbContext asm = s.Asm(s.Data.A);
        Assignment stored = await asm.Assignments.AsNoTracking().SingleAsync(x => x.CaseId == caseId, Cancel);
        asm.Add(new AssessmentOffer
        {
            OwnerTenantId = stored.OwnerTenantId,
            CaseId = caseId,
            OfferId = Guid.NewGuid(),
            State = "Accepted",
            CreatedAt = Now,
            CreatedByAccountId = stored.AcceptedByAccountId,
            ExpiresAt = Now,
        });
        await asm.SaveChangesAsync(Cancel);
        Guid otherOffer = asm.ChangeTracker.Entries<AssessmentOffer>().Single().Entity.OfferId;
        asm.Add(new Assignment
        {
            OwnerTenantId = stored.OwnerTenantId,
            CaseId = caseId,
            AssignmentId = Guid.NewGuid(),
            OfferId = otherOffer,
            State = "Active",
            AcceptedByAccountId = stored.AcceptedByAccountId,
            AcceptedAt = Now,
            UpdatedAt = Now,
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => asm.SaveChangesAsync(Cancel));
        foreach (HttpResponseMessage response in answers)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task AnOfferExpiresAfter24Hours_AndMayThenBeMadeAgain()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        Member assessor = await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);
        Guid offerId = await OfferAsync(broker, caseId);

        s.Host.Clock.Advance(TimeSpan.FromHours(25));
        // Both sessions have expired with the clock; these are issued at the new time.
        using HttpClient client = await s.SignedInAsync(assessor);
        using HttpClient brokerLater = await s.BrokerAsync(s.Data.A);

        Assert.Empty(await ItemsAsync(client, "/api/assessment-offers/mine"));
        using HttpResponseMessage late = await client.PostWithKeyAsync(Accept(offerId), new { }, NewKey());
        await AssertProblemAsync(late, HttpStatusCode.Conflict, "offer_expired");
        using HttpResponseMessage renewed = await brokerLater.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        Assert.Equal(HttpStatusCode.Created, renewed.StatusCode);
    }

    [Fact]
    public async Task RevokingAnOfferOrAssignment_EndsTheAccess_NeedsTheETag_AndAllowsANewOffer()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        using HttpClient client = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);
        var reason = new { reason = "Synthetic reason" };

        using HttpResponseMessage offered = await broker.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        Guid offerId = (await ReadBodyAsync(offered)).GetProperty("offerId").GetGuid();
        string revokeOffer = $"/api/assessment-offers/{offerId}/revoke";
        using HttpResponseMessage staleOffer = await broker.PostWithHeaderIfMatchAsync(
            revokeOffer, reason, "\"c3RhbGU\"");
        await AssertProblemAsync(staleOffer, HttpStatusCode.PreconditionFailed, "stale_version");
        using HttpResponseMessage withdrawn = await broker.PostWithHeaderIfMatchAsync(
            revokeOffer, reason, offered.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, withdrawn.StatusCode);
        using HttpResponseMessage tooLate = await client.PostWithKeyAsync(Accept(offerId), new { }, NewKey());
        await AssertProblemAsync(tooLate, HttpStatusCode.Conflict, "offer_not_open");

        using HttpResponseMessage accepted = await client.PostWithKeyAsync(
            Accept(await OfferAsync(broker, caseId)), new { }, NewKey());
        Guid id = (await ReadBodyAsync(accepted)).GetProperty("assignmentId").GetGuid();
        string revoke = $"/api/assignments/{id}/revoke";
        using HttpResponseMessage missing = await broker.PostWithHeaderIfMatchAsync(revoke, reason);
        await AssertProblemAsync(missing, HttpStatusCode.PreconditionRequired, "precondition_required");
        using HttpResponseMessage revoked = await broker.PostWithHeaderIfMatchAsync(
            revoke, reason, accepted.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);

        using HttpResponseMessage read = await client.GetAsync(Report(id), Cancel);
        using HttpResponseMessage write = await client.PutIfMatchAsync(
            Report(id), Draft(1), revoked.Headers.ETag!.Tag);
        using HttpResponseMessage upload = await UploadAsync(client, id);
        await AssertProblemAsync(read, HttpStatusCode.NotFound, "resource_unavailable");
        await AssertProblemAsync(write, HttpStatusCode.Conflict, "assignment_not_active");
        await AssertProblemAsync(upload, HttpStatusCode.NotFound, "resource_unavailable");
        await OfferAsync(broker, caseId);
        Assert.Contains("Assignment.Revoke", await s.ActionsAsync(s.Data.A.Broker.AccountId));
    }

    [Fact]
    public async Task ReassignmentDoesNotGiveTheSameAssessorAccessToTheEarlierAttachments()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        using HttpClient assessor = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));

        using HttpResponseMessage first = await assessor.PostWithKeyAsync(Accept(await OfferAsync(broker, caseId)), new { }, NewKey());
        Guid oldAssignment = (await ReadBodyAsync(first)).GetProperty("assignmentId").GetGuid();
        Guid oldFile = await UploadedAsync(assessor, oldAssignment);
        using HttpResponseMessage withdrawn = await broker.PostWithHeaderIfMatchAsync($"/api/assignments/{oldAssignment}/revoke",
            new { reason = "Synthetic reassignment" }, first.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, withdrawn.StatusCode);

        using HttpResponseMessage second = await assessor.PostWithKeyAsync(Accept(await OfferAsync(broker, caseId)), new { }, NewKey());
        Guid newAssignment = (await ReadBodyAsync(second)).GetProperty("assignmentId").GetGuid();
        Assert.Empty(await ItemsAsync(assessor, Files(newAssignment)));

        using HttpResponseMessage oldDownload = await assessor.GetAsync($"{Files(newAssignment)}/{oldFile}/content", Cancel);
        await AssertProblemAsync(oldDownload, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage oldReference = await assessor.PutIfMatchAsync(Report(newAssignment), Draft(1000, oldFile),
            second.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.BadRequest, oldReference.StatusCode);

        Guid newFile = await UploadedAsync(assessor, newAssignment);
        Assert.Equal(newFile, Assert.Single(await ItemsAsync(assessor, Files(newAssignment))).GetProperty("attachmentId").GetGuid());
        using HttpResponseMessage valid = await assessor.PutIfMatchAsync(Report(newAssignment), Draft(1000, newFile), second.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
    }

    [Fact]
    public async Task AnotherBrokerage_CanNeitherSeeNorActOnAnything()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        using HttpClient otherBroker = await s.BrokerAsync(s.Data.B);
        using HttpClient client = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));
        using HttpClient stranger = await s.SignedInAsync(await s.AddMemberAsync(s.Data.B, RoleTypes.Assessor));
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);
        using HttpResponseMessage offered = await broker.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        Guid offerId = (await ReadBodyAsync(offered)).GetProperty("offerId").GetGuid();

        Assert.Empty(await ItemsAsync(stranger, "/api/assessment-offers/mine"));
        HttpResponseMessage[] refused =
        [
            await stranger.PostWithKeyAsync(Accept(offerId), new { }, NewKey()),
            await otherBroker.PostWithKeyAsync(Offers(caseId), new { }, NewKey()),
            await otherBroker.GetAsync($"/api/cases/{caseId}/assessment", Cancel),
            await otherBroker.PostWithHeaderIfMatchAsync(
                $"/api/assessment-offers/{offerId}/revoke", new { reason = "Synthetic" }, offered.Headers.ETag!.Tag),
        ];
        using HttpResponseMessage accepted = await client.PostWithKeyAsync(Accept(offerId), new { }, NewKey());
        Guid id = (await ReadBodyAsync(accepted)).GetProperty("assignmentId").GetGuid();
        string version = accepted.Headers.ETag!.Tag;
        HttpResponseMessage[] after =
        [
            await stranger.GetAsync(Report(id), Cancel),
            await stranger.PutIfMatchAsync(Report(id), Draft(1), version),
            await stranger.GetAsync(Files(id), Cancel),
            await otherBroker.PostWithHeaderIfMatchAsync(
                $"/api/assignments/{id}/revoke", new { reason = "Synthetic" }, version),
            await otherBroker.PostIfMatchAsync(Report(id) + "/versions/1/approve", version),
        ];

        foreach (HttpResponseMessage response in refused.Concat(after))
        {
            await AssertProblemAsync(response, HttpStatusCode.NotFound, "resource_unavailable");
            response.Dispose();
        }
    }

    [Fact]
    public async Task EachRole_DoesOnlyItsOwnPart_AndAnotherAssessorSeesNothingOfTheAssignment()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        using HttpClient operatorClient =
            await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Operator));
        using HttpClient client = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));
        using HttpClient colleague = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);

        using HttpResponseMessage cannotOffer = await client.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        using HttpResponseMessage cannotSee = await client.GetAsync($"/api/cases/{caseId}", Cancel);
        using HttpResponseMessage cannotList = await broker.GetAsync("/api/assessment-offers/mine", Cancel);
        await AssertProblemAsync(cannotOffer, HttpStatusCode.Forbidden, "permission_denied");
        await AssertProblemAsync(cannotSee, HttpStatusCode.Forbidden, "permission_denied");
        await AssertProblemAsync(cannotList, HttpStatusCode.Forbidden, "permission_denied");

        JsonElement operatorPermissions = (await ReadAsync(operatorClient, $"/api/cases/{caseId}/assessment")).GetProperty("permissions");
        Assert.True(operatorPermissions.GetProperty("manageOffers").GetBoolean());
        Assert.False(operatorPermissions.GetProperty("reviewReports").GetBoolean());
        Assert.False(operatorPermissions.GetProperty("revokeAssignments").GetBoolean());
        JsonElement brokerPermissions = (await ReadAsync(broker, $"/api/cases/{caseId}/assessment")).GetProperty("permissions");
        Assert.True(brokerPermissions.GetProperty("reviewReports").GetBoolean());
        Assert.True(brokerPermissions.GetProperty("revokeAssignments").GetBoolean());

        Guid offerId = await OfferAsync(operatorClient, caseId);
        using HttpResponseMessage accepted = await client.PostWithKeyAsync(Accept(offerId), new { }, NewKey());
        Guid id = (await ReadBodyAsync(accepted)).GetProperty("assignmentId").GetGuid();
        string version = accepted.Headers.ETag!.Tag;

        using HttpResponseMessage notTheirs = await colleague.GetAsync(Report(id), Cancel);
        using HttpResponseMessage notTheirFiles = await colleague.GetAsync(Files(id), Cancel);
        await AssertProblemAsync(notTheirs, HttpStatusCode.NotFound, "resource_unavailable");
        await AssertProblemAsync(notTheirFiles, HttpStatusCode.NotFound, "resource_unavailable");

        using HttpResponseMessage noRevoke = await operatorClient.PostWithHeaderIfMatchAsync(
            $"/api/assignments/{id}/revoke", new { reason = "Synthetic" }, version);
        using HttpResponseMessage noApprove = await operatorClient.PostIfMatchAsync(
            Report(id) + "/versions/1/approve", version);
        using HttpResponseMessage noCorrection = await client.PostWithHeaderIfMatchAsync(
            Report(id) + "/request-correction", new { reason = "Synthetic" }, version);
        await AssertProblemAsync(noRevoke, HttpStatusCode.Forbidden, "permission_denied");
        await AssertProblemAsync(noApprove, HttpStatusCode.Forbidden, "permission_denied");
        await AssertProblemAsync(noCorrection, HttpStatusCode.Forbidden, "permission_denied");
    }

    /// <summary>The status follows every step, says whose turn it is and nothing else, and leaves no report disclosure behind.</summary>
    [Fact]
    public async Task TheStatus_FollowsTheAssessment_SaysWhoseTurnItIs_AndDisclosesNoReport()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        using HttpClient operatorClient = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Operator));
        using HttpClient assessor = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);

        async Task ExpectAsync(string status, string forBroker, string forOperator)
        {
            foreach ((HttpClient client, string turn) in new[] { (broker, forBroker), (operatorClient, forOperator) })
            {
                JsonElement body = await ReadAsync(client, Status(caseId));
                Assert.Equal(["status", "turn"], body.EnumerateObject().Select(x => x.Name));
                Assert.Equal((status, turn), (body.GetProperty("status").GetString(), body.GetProperty("turn").GetString()));
            }
        }

        await ExpectAsync("NotOffered", "You", "You");
        using HttpResponseMessage offered = await broker.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        await ExpectAsync("Offered", "Assessor", "Assessor");
        using HttpResponseMessage withdrawn = await broker.PostWithHeaderIfMatchAsync(
            $"/api/assessment-offers/{(await ReadBodyAsync(offered)).GetProperty("offerId").GetGuid()}/revoke",
            new { reason = "Synthetic" }, offered.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, withdrawn.StatusCode);
        await ExpectAsync("OfferEnded", "You", "You");

        using HttpResponseMessage accepted = await assessor.PostWithKeyAsync(Accept(await OfferAsync(broker, caseId)), new { }, NewKey());
        Guid id = (await ReadBodyAsync(accepted)).GetProperty("assignmentId").GetGuid();
        await ExpectAsync("Accepted", "Assessor", "Assessor");
        string progress = $"/api/assignments/{id}/progress";
        using HttpResponseMessage started = await assessor.PutIfMatchAsync(progress, new { state = "InProgress" }, accepted.Headers.ETag!.Tag);
        await ExpectAsync("InProgress", "Assessor", "Assessor");
        using HttpResponseMessage waiting = await assessor.PutIfMatchAsync(progress,
            new { state = "AwaitingDocuments", reason = "Synthetic" }, started.Headers.ETag!.Tag);
        await ExpectAsync("AwaitingDocuments", "Assessor", "Assessor");
        using HttpResponseMessage resumed = await assessor.PutIfMatchAsync(progress,
            new { state = "InProgress", reason = "Synthetic" }, waiting.Headers.ETag!.Tag);
        using HttpResponseMessage saved = await assessor.PutIfMatchAsync(Report(id), Draft(1000), resumed.Headers.ETag!.Tag);
        using HttpResponseMessage submitted = await assessor.PostIfMatchAsync(Report(id) + "/submit", saved.Headers.ETag!.Tag);

        // The operator holds the review permission in the data, but the role type may never use it.
        await ExpectAsync("ReportSubmitted", "You", "Broker");
        using HttpResponseMessage approved = await broker.PostIfMatchAsync(Report(id) + "/versions/1/approve", submitted.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        await ExpectAsync("ReportApproved", "None", "None");

        Assert.DoesNotContain("Assessment.ReadReportHistory", await s.ActionsAsync(s.Data.A.Broker.AccountId));
        await ReadAsync(broker, $"/api/cases/{caseId}/assessment");
        Assert.Contains("Assessment.ReadReportHistory", await s.ActionsAsync(s.Data.A.Broker.AccountId));
    }

    [Fact]
    public async Task TheStatus_OfACaseThatIsNotReadyOrNotOpen_IsNobodysTurn_AndAnEndedReassessmentIsStillOwed()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        using HttpClient assessor = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));
        Guid unreviewed = await s.AddOpenCaseAsync(s.Data.A);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);

        async Task ExpectAsync(Guid id, string status, string turn)
        {
            JsonElement body = await ReadAsync(broker, Status(id));
            Assert.Equal((status, turn), (body.GetProperty("status").GetString(), body.GetProperty("turn").GetString()));
        }

        await ExpectAsync(unreviewed, "NotReady", "None");
        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET LossKind = 'Bodily' WHERE CaseId = @id", caseId);
        await ExpectAsync(caseId, "BodilyOnly", "None");
        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET LossKind = 'Financial' WHERE CaseId = @id", caseId);

        using HttpResponseMessage accepted = await assessor.PostWithKeyAsync(Accept(await OfferAsync(broker, caseId)), new { }, NewKey());
        Guid id = (await ReadBodyAsync(accepted)).GetProperty("assignmentId").GetGuid();
        using HttpResponseMessage saved = await assessor.PutIfMatchAsync(Report(id), Draft(1000), accepted.Headers.ETag!.Tag);
        using HttpResponseMessage submitted = await assessor.PostIfMatchAsync(Report(id) + "/submit", saved.Headers.ETag!.Tag);
        using HttpResponseMessage approved = await broker.PostIfMatchAsync(Report(id) + "/versions/1/approve", submitted.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        // The renewed round ends without a report. Only who may offer a reassessment is told that the turn is theirs.
        DateTimeOffset later = s.Host.Clock.GetUtcNow().AddMinutes(1);
        await using (AsmDbContext asm = s.Asm(s.Data.A))
        {
            asm.Add(new AssessmentOffer
            {
                OwnerTenantId = s.Data.A.Broker.TenantId, CaseId = caseId, OfferId = Guid.NewGuid(), State = "Expired",
                CreatedAt = later, CreatedByAccountId = s.Data.A.Broker.AccountId, ExpiresAt = later,
                PreviousAssignmentId = id, PreviousReportVersion = 1, ReassessmentReason = "Synthetic",
            });
            await asm.SaveChangesAsync(Cancel);
        }

        await ExpectAsync(caseId, "OfferEnded", "Broker");
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.Broker, TenantOperations.OfferReassessment);
        await ExpectAsync(caseId, "OfferEnded", "You");
        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET State = 'Closed' WHERE CaseId = @id", caseId);
        await ExpectAsync(caseId, "OfferEnded", "None");
    }

    [Fact]
    public async Task TheStatus_IsRefusedWhereTheAssessmentIsRefused()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient anonymous = s.Host.Anonymous();
        using HttpClient assessor = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.Assessor));
        using HttpClient insurer = await s.SignedInAsync(await s.AddMemberAsync(s.Data.A, RoleTypes.InsuranceClaimsOperator));
        using HttpClient otherBroker = await s.BrokerAsync(s.Data.B);
        using HttpClient broker = await s.BrokerAsync(s.Data.A);
        Guid caseId = await s.AddReviewedCaseAsync(s.Data.A);

        foreach ((HttpClient client, Guid id, HttpStatusCode status, string code) in new[]
        {
            (anonymous, caseId, HttpStatusCode.Unauthorized, "authentication_required"),
            (assessor, caseId, HttpStatusCode.Forbidden, "permission_denied"),
            (insurer, caseId, HttpStatusCode.Forbidden, "permission_denied"),
            (otherBroker, caseId, HttpStatusCode.NotFound, "resource_unavailable"),
            (broker, Guid.NewGuid(), HttpStatusCode.NotFound, "resource_unavailable"),
        })
        {
            using HttpResponseMessage ours = await client.GetAsync(Status(id), Cancel);
            using HttpResponseMessage existing = await client.GetAsync($"/api/cases/{id}/assessment", Cancel);
            await AssertProblemAsync(ours, status, code);
            await AssertProblemAsync(existing, status, code);
        }

        // Losing the permission takes effect on the next request.
        await ReadAsync(broker, Status(caseId));
        await s.Data.ExecuteAsync("""
            DELETE rolePermission
            FROM dbo.Org_RolePermission rolePermission
            JOIN dbo.Org_Permission permission ON rolePermission.PermissionId = permission.PermissionId
            WHERE rolePermission.OrganizationId = @id AND permission.OperationCode = 'Assessment.Read'
            """, s.Data.A.Broker.OrganizationId, rows: 2);
        using HttpResponseMessage lost = await broker.GetAsync(Status(caseId), Cancel);
        await AssertProblemAsync(lost, HttpStatusCode.Forbidden, "permission_denied");
    }

    /// <summary>The data step for roles made before these operations existed.</summary>
    [Fact]
    public async Task TheGrantStep_GivesEachRoleTypeOnlyItsOwnOperations()
    {
        await using TwoTenants data = await TwoTenants.SeedAsync(schema.RequireConnectionString());
        Broker a = data.A.Broker;
        await data.GrantRoleAsync(a, RoleTypes.Assessor);

        await using OrgDbContext org = OrgDbContext.Create(schema.RequireConnectionString());
        await org.Database.ExecuteSqlRawAsync(GrantAssessmentPermissions.GrantSql, Cancel);
        await org.Database.ExecuteSqlRawAsync(GrantAssessmentPermissions.GrantSql, Cancel);

        async Task<string[]> HeldAsync(string roleType) =>
            [.. (await (
                from role in org.OrganizationRoles
                join link in org.RolePermissions on role.RoleId equals link.RoleId
                join permission in org.Permissions on link.PermissionId equals permission.PermissionId
                where role.OrganizationId == a.OrganizationId && role.RoleTypeCode == roleType
                select permission.OperationCode).ToListAsync(Cancel))
                .Where(x => !x.StartsWith("Case.", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)];

        Assert.Equal(
            ["Assessment.Read", "AssessmentOffer.Manage", "Assignment.Revoke", "Report.Review"],
            await HeldAsync(RoleTypes.Broker));
        Assert.Equal(["AssessmentOffer.Respond", "Assignment.Work"], await HeldAsync(RoleTypes.Assessor));
    }

    private static string Offers(Guid caseId) => $"/api/cases/{caseId}/assessment-offers";

    private static string Status(Guid caseId) => $"/api/cases/{caseId}/assessment/status";

    private static string Accept(Guid offerId) => $"/api/assessment-offers/{offerId}/accept";

    private static string Report(Guid assignmentId) => $"/api/assignments/{assignmentId}/report";

    private static string Files(Guid assignmentId) => $"/api/assignments/{assignmentId}/attachments";

    private static string NewKey() => Guid.NewGuid().ToString("N");

    private static object Draft(long amount, params Guid[] attachmentIds) =>
        new { estimatedFinancialAmountRials = amount, notes = "Synthetic note", attachmentIds };

    private static async Task<Guid> OfferAsync(HttpClient staff, Guid caseId)
    {
        using HttpResponseMessage response = await staff.PostWithKeyAsync(Offers(caseId), new { }, NewKey());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadBodyAsync(response)).GetProperty("offerId").GetGuid();
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client, string path)
    {
        using HttpResponseMessage response = await client.GetAsync(path, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadBodyAsync(response);
    }

    private static async Task<JsonElement[]> ItemsAsync(HttpClient client, string path) =>
        [.. (await ReadAsync(client, path)).GetProperty("items").EnumerateArray()];

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, Guid assignmentId)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, Files(assignmentId))
        {
            Content = new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7 synthetic")),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        request.Content.Headers.ContentDisposition =
            new ContentDispositionHeaderValue("attachment") { FileNameStar = "synthetic.pdf" };
        return await client.SendAsync(request, Cancel);
    }

    private static async Task<Guid> UploadedAsync(HttpClient client, Guid assignmentId)
    {
        using HttpResponseMessage response = await UploadAsync(client, assignmentId);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadBodyAsync(response)).GetProperty("attachmentId").GetGuid();
    }

    private sealed record Member(Guid AccountId, Guid MembershipId, Guid OrganizationId);

    /// <summary>Two committed tenants, extra members of them, and a running API with test file providers.</summary>
    private sealed class Scenario(
        string connectionString, TwoTenants data, ApiTestHost host, TemporaryFolder folder) : IAsyncDisposable
    {
        private readonly List<Guid> accounts = [];

        internal TwoTenants Data => data;

        internal ApiTestHost Host => host;

        internal static async Task<Scenario> StartAsync(SqlSchemaFixture schema, string? browserMount = null)
        {
            string connectionString = schema.RequireConnectionString();
            TwoTenants data = await TwoTenants.SeedAsync(connectionString);
            foreach (SeededTenant tenant in new[] { data.A, data.B })
            {
                await data.GrantRoleAsync(
                    tenant.Broker, RoleTypes.Broker, TenantOperations.ManageAssessmentOffers,
                    TenantOperations.ReadAssessment, TenantOperations.RevokeAssignments,
                    TenantOperations.ReviewReports);
            }

            TemporaryFolder folder = new();
            ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString)
            {
                WithProviders = true,
                Environment = browserMount is null ? "Production" : "Development",
                ServeUi = browserMount is not null,
                BrowserJourney = browserMount is not null,
                Configuration = browserMount is null ? [] : new() { ["TenantRouting:PathBase"] = browserMount },
                ConfigureServices = services =>
                {
                    services.AddSingleton<IPrivateFileStore>(
                        new DevLocalFileStore(folder.Path, AppContext.BaseDirectory));
                    services.AddSingleton<IFileScanner>(new ScriptedScanner());
                },
            });
            return new Scenario(connectionString, data, host, folder);
        }

        internal Task<HttpClient> BrokerAsync(SeededTenant tenant) => host.SignedInAsync(
            tenant.Broker.AccountId, tenant.Broker.MembershipId, tenant.Broker.OrganizationId);

        internal Task<HttpClient> SignedInAsync(Member member) =>
            host.SignedInAsync(member.AccountId, member.MembershipId, member.OrganizationId);

        /// <summary>A further member of the tenant's brokerage holding one role.</summary>
        internal async Task<Member> AddMemberAsync(SeededTenant tenant, string roleType)
        {
            Member member = new(Guid.NewGuid(), Guid.NewGuid(), tenant.Broker.OrganizationId);
            await using (IamDbContext iam = IamDbContext.Create(connectionString))
            {
                iam.Add(new Account
                {
                    AccountId = member.AccountId,
                    AccountStatus = "Active",
                    SecurityGeneration = 1,
                    CreatedAt = Now,
                });
                iam.Add(new StaffCredential
                {
                    StaffCredentialId = Guid.NewGuid(),
                    AccountId = member.AccountId,
                    LoginIdentifierKey = member.AccountId.ToString("N"),
                    CredentialState = "Active",
                    PasswordVerifier = "synthetic-session-fixture",
                    FactorVersion = 1,
                    ChangedAt = Now,
                });
                await iam.SaveChangesAsync(Cancel);
            }

            accounts.Add(member.AccountId);
            await using (OrgDbContext org = OrgDbContext.Create(connectionString))
            {
                org.Add(new Membership
                {
                    MembershipId = member.MembershipId,
                    AccountId = member.AccountId,
                    OrganizationId = member.OrganizationId,
                    MembershipState = "Active",
                    EffectiveFrom = Now,
                });
                await org.SaveChangesAsync(Cancel);
            }

            TenantOperation[] operations = roleType switch
            {
                RoleTypes.Assessor =>
                    [TenantOperations.RespondToAssessmentOffers, TenantOperations.WorkOnAssignments],
                // Everything a broker could hold, to show that the role type decides.
                _ =>
                [
                    TenantOperations.ReadCase, TenantOperations.ManageAssessmentOffers,
                    TenantOperations.ReadAssessment, TenantOperations.RevokeAssignments,
                    TenantOperations.ReviewReports,
                ],
            };
            await data.GrantRoleAsync(
                new Broker(member.AccountId, member.OrganizationId, tenant.Broker.TenantId, member.MembershipId),
                roleType, operations);
            return member;
        }

        internal async Task<Guid> AddOpenCaseAsync(SeededTenant tenant)
        {
            CaseRecord record = NewDraftCase(tenant.Broker);
            record.LossKind = "Financial";
            record.State = "Open";
            await using CaseDbContext cases =
                CaseDbContext.Create(connectionString, TestTenant.For(tenant.Broker.TenantId));
            cases.Add(record);
            await cases.SaveChangesAsync(Cancel);
            return record.CaseId;
        }

        internal async Task<Guid> AddReviewedCaseAsync(SeededTenant tenant, bool withVehicle = false)
        {
            Guid caseId = await AddOpenCaseAsync(tenant);
            await using CaseDbContext cases =
                CaseDbContext.Create(connectionString, TestTenant.For(tenant.Broker.TenantId));
            if (withVehicle)
            {
                cases.Add(new CaseVehicle { CaseId = caseId, OwnerTenantId = tenant.Broker.TenantId,
                    VehicleId = Guid.NewGuid(), Position = 1, VehicleModel = "Synthetic" });
            }
            cases.Add(new CaseReview
            {
                OwnerTenantId = tenant.Broker.TenantId,
                CaseId = caseId,
                ConfirmedAt = Now,
                ConfirmedByAccountId = tenant.Broker.AccountId,
            });
            await cases.SaveChangesAsync(Cancel);
            return caseId;
        }

        internal AsmDbContext Asm(SeededTenant tenant) =>
            AsmDbContext.Create(connectionString, TestTenant.For(tenant.Broker.TenantId));

        internal async Task<string[]> ActionsAsync(Guid accountId)
        {
            await using AudDbContext audit = AudDbContext.Create(connectionString);
            return await audit.AuditEnvelopes.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.ActorAccountId == accountId)
                .Select(x => x.ActionCode)
                .ToArrayAsync(Cancel);
        }

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await data.DisposeAsync();
            // Their rows in the tenants are gone; audit records stay and do not refer by key.
            // Sessions and other sign-in rows go first. Rows already gone are not an error.
            const string Delete =
                """
                DELETE dbo.Iam_ReferenceSession WHERE AccountId = @id;
                DELETE dbo.Iam_AuthenticationChallenge WHERE AccountId = @id;
                DELETE dbo.Iam_StaffCredential WHERE AccountId = @id;
                DELETE dbo.Iam_PhoneCredential WHERE AccountId = @id;
                DELETE dbo.Iam_Account WHERE AccountId = @id;
                """;

            await using (SqlConnection connection = new(connectionString))
            {
                await connection.OpenAsync(CancellationToken.None);
                foreach (Guid account in accounts)
                {
                    await using SqlCommand command = new(Delete, connection);
                    command.Parameters.AddWithValue("@id", account);
                    await command.ExecuteNonQueryAsync(CancellationToken.None);
                }
            }

            folder.Dispose();
        }
    }
}
