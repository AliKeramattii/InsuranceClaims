using System.Net;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlClaimDraftTests(SqlSchemaFixture schema)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FinancialSummaryRequiresTheIndependentPermissionAndCountsOnlyCurrentValidPayments()
    {
        string connectionString = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connectionString);
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString));
        var owner = data.A.Broker;
        await data.GrantRoleAsync(owner, RoleTypes.Broker, TenantOperations.ManageClaimDrafts);
        await data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET State = 'Open' WHERE CaseId = @id", data.A.CaseId);
        using HttpClient broker = await SignInAsync(host, data.A);
        using HttpResponseMessage created = await broker.PostWithKeyAsync(
            $"/api/cases/{data.A.CaseId}/claims", new { }, "synthetic-finance-claim");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        Guid requestId = (await ReadBodyAsync(created)).GetProperty("requestId").GetGuid();
        string claimPath = created.Headers.Location!.OriginalString;
        string path = claimPath + "/financial-summary";
        string totals = $"/api/cases/{data.A.CaseId}/claims/financial-summary";
        using (var refusal = await broker.GetAsync(totals, Cancel))
            await AssertProblemAsync(refusal, HttpStatusCode.Forbidden, "permission_denied");
        string amountHistory = claimPath + "/approved-amount/history";
        using HttpResponseMessage denied = await broker.GetAsync(path, Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "permission_denied");
        using HttpResponseMessage deniedHistory = await broker.GetAsync(amountHistory, Cancel);
        await AssertProblemAsync(deniedHistory, HttpStatusCode.Forbidden, "permission_denied");

        await data.GrantRoleAsync(owner, RoleTypes.Broker, TenantOperations.ReadClaimFinancials);
        using HttpClient passwordOnly = await host.SignedInAsync(owner.AccountId, owner.MembershipId,
            owner.OrganizationId, AuthLevels.Password);
        using HttpResponseMessage needsMfa = await passwordOnly.GetAsync(path, Cancel);
        using (var refusal = await passwordOnly.GetAsync(totals, Cancel))
            await AssertProblemAsync(refusal, HttpStatusCode.Forbidden, "mfa_required");
        await AssertProblemAsync(needsMfa, HttpStatusCode.Forbidden, "mfa_required");
        using HttpResponseMessage historyNeedsMfa = await passwordOnly.GetAsync(amountHistory, Cancel);
        await AssertProblemAsync(historyNeedsMfa, HttpStatusCode.Forbidden, "mfa_required");
        await data.GrantRoleAsync(data.B.Broker, RoleTypes.Broker, TenantOperations.ReadClaimFinancials);
        using HttpClient outsider = await SignInAsync(host, data.B);
        using HttpResponseMessage foreign = await outsider.GetAsync(path, Cancel);
        using (var refusal = await outsider.GetAsync(totals, Cancel))
            await AssertProblemAsync(refusal, HttpStatusCode.NotFound, "resource_unavailable");
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage foreignHistory = await outsider.GetAsync(amountHistory, Cancel);
        await AssertProblemAsync(foreignHistory, HttpStatusCode.NotFound, "resource_unavailable");

        using HttpResponseMessage unknown = await broker.GetAsync(path, Cancel);
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await ReadBodyAsync(unknown)).GetProperty("balanceRials").ValueKind);

        await data.GrantRoleAsync(owner, RoleTypes.Broker, TenantOperations.RecordVerifiedExternalPayment);
        broker.DefaultRequestHeaders.Add("If-Match", created.Headers.ETag!.Tag);
        using HttpResponseMessage prematurity = await broker.PostWithKeyAsync(created.Headers.Location!.OriginalString + "/payments/verified",
            new { amountRials = "100", paymentDate = "2026-01-01", receiptDocumentId = data.A.DocumentId,
                receiptVersionId = Guid.NewGuid() }, "synthetic-verified-payment");
        await AssertProblemAsync(prematurity, HttpStatusCode.Conflict, "accepted_claim_required");
        broker.DefaultRequestHeaders.Remove("If-Match");

        await SeedFinancialVersionsAsync(connectionString, data.A, requestId);
        using (var aggregate = await broker.GetAsync(totals, Cancel))
        {
            Assert.Equal(HttpStatusCode.OK, aggregate.StatusCode);
            Assert.Equal("125", (await ReadBodyAsync(aggregate)).GetProperty("paidAmountRials").GetString());
        }
        using HttpResponseMessage response = await broker.GetAsync(path, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var summary = await ReadBodyAsync(response);
        Assert.Equal("100", summary.GetProperty("approvedAmountRials").GetString());
        Assert.Equal("125", summary.GetProperty("paidAmountRials").GetString());
        Assert.Equal("-25", summary.GetProperty("balanceRials").GetString());
        Assert.Equal("25", summary.GetProperty("overpaymentRials").GetString());
        Assert.Equal(2, summary.GetProperty("settlement").GetProperty("approvedAmountVersion").GetInt32());
        Assert.Contains(await data.AuditAsync(data.A), x => x.ActionCode == "ClaimFinance.Read");

        using HttpResponseMessage history = await broker.GetAsync(amountHistory, Cancel);
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        Assert.True(history.Headers.CacheControl?.NoStore);
        var decisions = (await ReadBodyAsync(history)).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(["100", "90"], decisions.Select(item => item.GetProperty("amountRials").GetString()));
        Assert.All(decisions, item => Assert.Equal(owner.AccountId, item.GetProperty("recordedByAccountId").GetGuid()));
        using HttpResponseMessage earlier = await broker.GetAsync(amountHistory + "?beforeVersion=2", Cancel);
        Assert.Equal(1, Assert.Single((await ReadBodyAsync(earlier)).GetProperty("items").EnumerateArray())
            .GetProperty("versionNumber").GetInt32());
        using HttpResponseMessage invalidCursor = await broker.GetAsync(amountHistory + "?beforeVersion=0", Cancel);
        await AssertProblemAsync(invalidCursor, HttpStatusCode.BadRequest, "invalid_request");
        Assert.Equal(2, (await data.AuditAsync(data.A)).Count(x => x.ActionCode == "ClaimAmount.ReadHistory"));

        using HttpResponseMessage reportPage = await broker.GetAsync("/api/reports/payments?state=Valid&limit=1", Cancel);
        Assert.Equal(HttpStatusCode.OK, reportPage.StatusCode);
        var operational = await ReadBodyAsync(reportPage);
        Assert.Equal("125", operational.GetProperty("validAmountRials").GetString());
        Assert.Equal(2, Assert.Single(operational.GetProperty("counts").EnumerateArray()).GetProperty("count").GetInt64());
        Assert.Equal(1, operational.GetProperty("nextOffset").GetInt32());
        Assert.Equal(data.A.CaseId,
            Assert.Single(operational.GetProperty("items").EnumerateArray()).GetProperty("caseId").GetGuid());
        // Who reads payments but no cases sees the row without its case.
        await data.ExecuteAsync("""
            DELETE link FROM dbo.Org_RolePermission link JOIN dbo.Org_Permission permission
                ON permission.PermissionId = link.PermissionId
            WHERE link.OrganizationId = @id AND permission.OperationCode = 'Case.Read';
            """, owner.OrganizationId);
        using (HttpResponseMessage withoutCases = await broker.GetAsync("/api/reports/payments?state=Valid&limit=1", Cancel))
        {
            Assert.Equal(HttpStatusCode.OK, withoutCases.StatusCode);
            Assert.False(Assert.Single((await ReadBodyAsync(withoutCases)).GetProperty("items").EnumerateArray())
                .TryGetProperty("caseId", out _));
        }

        await data.GrantRoleAsync(owner, RoleTypes.Broker, TenantOperations.ReadCase);
        using HttpResponseMessage otherTenantReport = await outsider.GetAsync("/api/reports/payments", Cancel);
        Assert.Equal(HttpStatusCode.OK, otherTenantReport.StatusCode);
        var outside = await ReadBodyAsync(otherTenantReport);
        Assert.Empty(outside.GetProperty("counts").EnumerateArray());
        Assert.Equal("0", outside.GetProperty("validAmountRials").GetString());
        Guid visiblePayment = Assert.Single(operational.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        using HttpResponseMessage matchedReport = await broker.GetAsync($"/api/reports/payments?id={visiblePayment}", Cancel);
        var matched = await ReadBodyAsync(matchedReport);
        Assert.Equal(visiblePayment, Assert.Single(matched.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(1, Assert.Single(matched.GetProperty("counts").EnumerateArray()).GetProperty("count").GetInt64());
        using HttpResponseMessage hiddenReport = await outsider.GetAsync($"/api/reports/payments?id={visiblePayment}", Cancel);
        using HttpResponseMessage missingReport = await outsider.GetAsync($"/api/reports/payments?id={Guid.NewGuid()}", Cancel);
        foreach (var responseWithNoRows in new[] { hiddenReport, missingReport })
        {
            var empty = await ReadBodyAsync(responseWithNoRows);
            Assert.Empty(empty.GetProperty("items").EnumerateArray());
            Assert.Empty(empty.GetProperty("counts").EnumerateArray());
            Assert.Equal("0", empty.GetProperty("validAmountRials").GetString());
            Assert.Equal(System.Text.Json.JsonValueKind.Null, empty.GetProperty("nextOffset").ValueKind);
        }

        string readiness = $"/api/cases/{data.A.CaseId}/closure-readiness";
        using HttpResponseMessage overpaid = await broker.GetAsync(readiness, Cancel);
        var beforeReport = (await ReadBodyAsync(overpaid)).GetProperty("blockers").EnumerateArray().Select(x => x.GetString());
        Assert.Contains("payment_excess", beforeReport);
        Assert.DoesNotContain("financial_discrepancy_open", beforeReport);

        string payments = created.Headers.Location!.OriginalString + "/payments";
        using HttpResponseMessage paymentList = await broker.GetAsync(payments, Cancel);
        Assert.Equal(HttpStatusCode.OK, paymentList.StatusCode);
        var current = Assert.Single((await ReadBodyAsync(paymentList)).GetProperty("items").EnumerateArray(),
            x => x.GetProperty("amountRials").GetString() == "55");
        Guid paymentId = current.GetProperty("paymentId").GetGuid();
        int paymentVersion = current.GetProperty("versionNumber").GetInt32();
        using HttpResponseMessage paymentHistory = await broker.GetAsync($"{payments}/{paymentId}/history", Cancel);
        Assert.Equal(HttpStatusCode.OK, paymentHistory.StatusCode);
        Assert.Equal(["55", "90"], (await ReadBodyAsync(paymentHistory)).GetProperty("items").EnumerateArray()
            .Select(x => x.GetProperty("amountRials").GetString()));
        string voidPath = $"{payments}/{paymentId}/void";
        var voidInput = new { paymentVersionNumber = paymentVersion, reason = "Synthetic void request",
            evidenceDocumentId = data.A.DocumentId, evidenceVersionId = Guid.NewGuid() };
        broker.DefaultRequestHeaders.Add("If-Match", created.Headers.ETag!.Tag);
        using HttpResponseMessage deniedVoid = await broker.PostWithKeyAsync(voidPath, voidInput, "synthetic-void");
        await AssertProblemAsync(deniedVoid, HttpStatusCode.Forbidden, "permission_denied");
        await data.GrantRoleAsync(owner, RoleTypes.Broker, TenantOperations.VoidExternalPayments);
        using HttpResponseMessage stillDenied = await broker.PostWithKeyAsync(voidPath, voidInput, "synthetic-void");
        await AssertProblemAsync(stillDenied, HttpStatusCode.Forbidden, "fresh_mfa_required");
        broker.DefaultRequestHeaders.Remove("If-Match");

        string reportPath = payments + $"/{paymentId}/discrepancies";
        var report = new { paymentVersionNumber = paymentVersion, reason = "Synthetic discrepancy report" };
        const string Key = "synthetic-financial-discrepancy";
        using HttpResponseMessage unauthorizedReport = await broker.PostWithKeyAsync(reportPath, report, Key);
        await AssertProblemAsync(unauthorizedReport, HttpStatusCode.Forbidden, "permission_denied");

        await data.GrantRoleAsync(owner, RoleTypes.Broker, TenantOperations.ReportPaymentDiscrepancies);
        using HttpResponseMessage stale = await broker.PostWithKeyAsync(reportPath,
            new { paymentVersionNumber = paymentVersion - 1, report.reason }, Key);
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "payment_version_changed");
        using HttpResponseMessage recorded = await broker.PostWithKeyAsync(reportPath, report, Key);
        Assert.Equal(HttpStatusCode.Created, recorded.StatusCode);
        using HttpResponseMessage replayed = await broker.PostWithKeyAsync(reportPath, report, Key);
        Assert.Equal(HttpStatusCode.Created, replayed.StatusCode);
        Assert.Equal("true", Assert.Single(replayed.Headers.GetValues("Idempotency-Replayed")));
        Guid discrepancyId = (await ReadBodyAsync(recorded)).GetProperty("discrepancyId").GetGuid();
        Assert.Equal(discrepancyId, (await ReadBodyAsync(replayed)).GetProperty("discrepancyId").GetGuid());
        Assert.Single(await data.AuditAsync(data.A), x => x.ActionCode == "PaymentDiscrepancy.Report");
        Assert.Single(await data.OutboxAsync(data.A), x => x.EventType == "PaymentDiscrepancyReported");

        using HttpResponseMessage reports = await broker.GetAsync(reportPath, Cancel);
        Assert.Equal(HttpStatusCode.OK, reports.StatusCode);
        var tracked = Assert.Single((await ReadBodyAsync(reports)).GetProperty("items").EnumerateArray());
        Assert.Equal(discrepancyId, tracked.GetProperty("discrepancyId").GetGuid());
        Assert.Equal(paymentVersion, tracked.GetProperty("paymentVersionNumber").GetInt32());
        Assert.Equal("Open", tracked.GetProperty("state").GetString());
        using HttpResponseMessage unavailable = await outsider.GetAsync(reportPath, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, unavailable.StatusCode);

        const string Queue = "/api/claims/payment-discrepancies?limit=1";
        using HttpResponseMessage queue = await broker.GetAsync(Queue, Cancel);
        Assert.Equal(HttpStatusCode.OK, queue.StatusCode);
        var queued = Assert.Single((await ReadBodyAsync(queue)).GetProperty("items").EnumerateArray());
        Assert.Equal(discrepancyId, queued.GetProperty("discrepancyId").GetGuid());
        Assert.Equal(data.A.CaseId, queued.GetProperty("caseId").GetGuid());
        using HttpResponseMessage unrelatedQueue = await outsider.GetAsync(Queue, Cancel);
        Assert.Equal(HttpStatusCode.OK, unrelatedQueue.StatusCode);
        Assert.Empty((await ReadBodyAsync(unrelatedQueue)).GetProperty("items").EnumerateArray());

        string investigationPath = $"{reportPath}/{discrepancyId}/investigation";
        var investigation = new { reason = "Synthetic receipt review" };
        string originalTag = reports.Headers.ETag!.Tag;
        await data.GrantRoleAsync(data.B.Broker, RoleTypes.Broker, TenantOperations.ReportPaymentDiscrepancies);
        using HttpResponseMessage foreignInvestigation = await outsider.PostWithHeaderIfMatchAsync(investigationPath, investigation, originalTag);
        await AssertProblemAsync(foreignInvestigation, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage started = await broker.PostWithHeaderIfMatchAsync(investigationPath, investigation, originalTag);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        string revisedTag = started.Headers.ETag!.Tag;
        Assert.NotEqual(originalTag, revisedTag);
        using HttpResponseMessage staleInvestigation = await broker.PostWithHeaderIfMatchAsync(investigationPath, investigation, originalTag);
        await AssertProblemAsync(staleInvestigation, HttpStatusCode.PreconditionFailed, "stale_version");
        using HttpResponseMessage duplicateInvestigation = await broker.PostWithHeaderIfMatchAsync(investigationPath, investigation, revisedTag);
        await AssertProblemAsync(duplicateInvestigation, HttpStatusCode.Conflict, "discrepancy_investigation_already_started");
        using HttpResponseMessage investigated = await broker.GetAsync(reportPath, Cancel);
        var active = Assert.Single((await ReadBodyAsync(investigated)).GetProperty("items").EnumerateArray());
        Assert.Equal("Open", active.GetProperty("state").GetString());
        Assert.Equal(owner.AccountId, active.GetProperty("investigationStartedByAccountId").GetGuid());
        Assert.Equal(investigation.reason, active.GetProperty("investigationReason").GetString());
        Assert.Single(await data.AuditAsync(data.A), x => x.ActionCode == "PaymentDiscrepancy.StartInvestigation");
        Assert.Single(await data.OutboxAsync(data.A), x => x.EventType == "PaymentDiscrepancyInvestigationStarted");

        var decision = new { reason = "Synthetic request to resolve", evidenceDocumentId = data.A.DocumentId,
            evidenceVersionId = Guid.NewGuid() };
        string resolution = $"{reportPath}/{discrepancyId}/resolution";
        using HttpResponseMessage deniedResolution = await broker.PostWithHeaderIfMatchAsync(resolution, decision, revisedTag);
        await AssertProblemAsync(deniedResolution, HttpStatusCode.Forbidden, "permission_denied");
        await data.GrantRoleAsync(owner, RoleTypes.Broker, TenantOperations.ResolvePaymentDiscrepancies);
        using HttpResponseMessage needsFresh = await broker.PostWithHeaderIfMatchAsync(resolution, decision, revisedTag);
        await AssertProblemAsync(needsFresh, HttpStatusCode.Forbidden, "fresh_mfa_required");
        broker.DefaultRequestHeaders.Add("If-Match", revisedTag);
        using HttpResponseMessage blocked = await broker.PostWithKeyAsync(voidPath, voidInput, "synthetic-void");
        await AssertProblemAsync(blocked, HttpStatusCode.Conflict, "payment_change_blocked");
        broker.DefaultRequestHeaders.Remove("If-Match");

        using HttpResponseMessage unchanged = await broker.GetAsync(path, Cancel);
        Assert.Equal("125", (await ReadBodyAsync(unchanged)).GetProperty("paidAmountRials").GetString());
        using HttpResponseMessage closure = await broker.GetAsync(readiness, Cancel);
        Assert.Equal(HttpStatusCode.OK, closure.StatusCode);
        var blockers = (await ReadBodyAsync(closure)).GetProperty("blockers").EnumerateArray().Select(x => x.GetString());
        Assert.Contains("claim_disposition_pending", blockers);
        Assert.Contains("financial_discrepancy_open", blockers);
        Assert.Contains("payment_excess", blockers);
        Assert.DoesNotContain("payment_outstanding", blockers);
    }

    [Fact]
    public async Task AZeroAggregateBalanceDoesNotSettlePaymentsFromAnUnresolvedFinancialBasis()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            ConfigureServices = services => services.AddSingleton<IFreshMfaEvidence, SettlementActionProof>(),
        });
        var owner = data.A.Broker;
        await data.GrantRoleAsync(owner, RoleTypes.Broker, TenantOperations.ManageClaimDrafts,
            TenantOperations.ReadClaimFinancials, TenantOperations.RecordClaimDisposition);
        await data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET State = 'Open' WHERE CaseId = @id", data.A.CaseId);
        using HttpClient broker = await SignInAsync(host, data.A);
        string casePath = $"/api/cases/{data.A.CaseId}";
        using HttpResponseMessage created = await broker.PostWithKeyAsync(casePath + "/claims", new { }, "synthetic-settlement-basis");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        string path = created.Headers.Location!.OriginalString;
        Guid requestId = (await ReadBodyAsync(created)).GetProperty("requestId").GetGuid();
        await SeedFinancialVersionsAsync(connection, data.A, requestId, approvedAmount: 125);
        await data.ExecuteAsync("UPDATE dbo.Clm_ClaimRequest SET State = 'Accepted' WHERE RequestId = @id", requestId);
        await using var claims = ClmDbContext.Create(connection, TestTenant.For(owner.TenantId));
        var version = await claims.Versions.SingleAsync(x => x.RequestId == requestId, Cancel);
        var payment = await claims.PaymentVersions.FirstAsync(x => x.RequestId == requestId && x.State == "Valid", Cancel);
        version.RecipientPartyId = payment.RecipientPartyId;
        await claims.SaveChangesAsync(Cancel);

        using HttpResponseMessage summary = await broker.GetAsync(path + "/financial-summary", Cancel);
        Assert.Equal(HttpStatusCode.OK, summary.StatusCode);
        var result = await ReadBodyAsync(summary);
        Assert.Equal("0", result.GetProperty("balanceRials").GetString());
        var readiness = result.GetProperty("settlement");
        Assert.Equal(System.Text.Json.JsonValueKind.Null, readiness.GetProperty("proposedOutcome").ValueKind);
        Assert.Equal("payment_basis_review_required", Assert.Single(readiness.GetProperty("blockers").EnumerateArray()).GetString());
        using HttpResponseMessage closure = await broker.GetAsync(casePath + "/closure-readiness", Cancel);
        Assert.Contains("payment_basis_review_required",
            (await ReadBodyAsync(closure)).GetProperty("blockers").EnumerateArray().Select(x => x.GetString()));
        var rowVersion = await claims.Requests.Where(x => x.RequestId == requestId).Select(x => x.RowVersion).SingleAsync(Cancel);
        using HttpResponseMessage blocked = await broker.PostWithHeaderIfMatchAsync(path + "/disposition",
            new { reason = "Synthetic settlement", evidenceDocumentId = data.A.DocumentId, evidenceVersionId = Guid.NewGuid() },
            $"\"{System.Buffers.Text.Base64Url.EncodeToString(rowVersion)}\"");
        await AssertProblemAsync(blocked, HttpStatusCode.Conflict, "claim_disposition_blocked");
        Assert.False(await claims.Dispositions.AnyAsync(x => x.RequestId == requestId, Cancel));
    }

    private sealed class SettlementActionProof : IFreshMfaEvidence
    {
        public Task<bool> IsValidAsync(HttpContext request, string operationCode, CancellationToken cancellationToken) =>
            Task.FromResult(operationCode == "ClaimDisposition.Record");
    }

    internal static async Task SeedFinancialVersionsAsync(string connectionString, SeededTenant owner, Guid requestId, decimal approvedAmount = 100)
    {
        Guid tenantId = owner.Broker.TenantId;
        Guid caseId = owner.CaseId;
        Guid partyId = Guid.NewGuid();
        TestTenant tenant = TestTenant.For(tenantId);
        await using CaseDbContext cases = CaseDbContext.Create(connectionString, tenant);
        cases.Add(new CaseParty { OwnerTenantId = tenantId, CaseId = caseId, PartyId = partyId, Position = 1 });
        await cases.SaveChangesAsync(Cancel);

        await using DocDbContext documents = DocDbContext.Create(connectionString, tenant);
        Guid receiptVersion = await documents.DocumentVersions.Where(x => x.DocumentId == owner.DocumentId)
            .Select(x => x.VersionId).SingleAsync(Cancel);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        await using ClmDbContext claims = ClmDbContext.Create(connectionString, tenant);
        claims.AmountDecisions.AddRange(new ClaimAmountDecision
        {
            OwnerTenantId = tenantId, CaseId = caseId, RequestId = requestId,
            ClaimVersionNumber = 1, VersionNumber = 1, AmountRials = 90,
            RecordedAt = now, RecordedByAccountId = owner.Broker.AccountId,
        }, new ClaimAmountDecision
        {
            OwnerTenantId = tenantId, CaseId = caseId, RequestId = requestId,
            ClaimVersionNumber = 1, VersionNumber = 2, AmountRials = approvedAmount,
            RecordedAt = now, RecordedByAccountId = owner.Broker.AccountId,
        });

        void AddPayment(params (decimal Amount, string State)[] versions)
        {
            Guid paymentId = Guid.NewGuid();
            claims.Payments.Add(new ClaimPayment
            {
                OwnerTenantId = tenantId, CaseId = caseId, RequestId = requestId, PaymentId = paymentId,
                PayerOrganizationId = owner.Broker.OrganizationId, RecordingOrganizationId = owner.Broker.OrganizationId,
            });
            for (int i = 0; i < versions.Length; i++)
            {
                var (amount, state) = versions[i];
                claims.PaymentVersions.Add(new ClaimPaymentVersion
                {
                    OwnerTenantId = tenantId, CaseId = caseId, RequestId = requestId, PaymentId = paymentId,
                    VersionNumber = i + 1, AmountDecisionVersionNumber = 1, AmountRials = amount, State = state,
                    Reason = state == "Voided" ? "Synthetic reversal" : null,
                    PaymentDate = DateOnly.FromDateTime(now.UtcDateTime), RecipientPartyId = partyId,
                    ReceiptDocumentId = owner.DocumentId, ReceiptVersionId = receiptVersion,
                    RecordedByAccountId = owner.Broker.AccountId, RecordedAt = now,
                });
            }
        }

        AddPayment((90m, "Valid"), (55m, "Valid"));
        AddPayment((70m, "Valid"));
        AddPayment((60m, "Valid"), (60m, "Voided"));
        AddPayment((1000m, "SuspectedDuplicate"));
        await claims.SaveChangesAsync(Cancel);
    }

    [Fact]
    public async Task ClaimPolicySlot_TracksSelectionAndRejectsRemovedSlotsWithoutVerifyingCoverage()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connection));
        foreach (SeededTenant tenant in new[] { data.A, data.B })
        {
            await data.GrantRoleAsync(tenant.Broker, RoleTypes.Broker, TenantOperations.ReadClaimDrafts,
                TenantOperations.ManageClaimDrafts, TenantOperations.UpdateCaseDetails);
        }
        await data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET State = 'Open' WHERE CaseId = @id", data.A.CaseId);
        using HttpClient broker = await SignInAsync(host, data.A);
        using HttpClient outsider = await SignInAsync(host, data.B);
        string root = $"/api/cases/{data.A.CaseId}";
        var first = new { side = "AtFaultParty", coverage = "ThirdParty" };
        var next = new { side = "InjuredParty", coverage = "Body" };

        using HttpResponseMessage policies = await broker.PutIfMatchAsync(root + "/insurance-policies",
            new { policies = new[] { first } }, await data.ETagAsync(data.A));
        Assert.Equal(HttpStatusCode.OK, policies.StatusCode);
        using HttpResponseMessage created = await broker.PostWithKeyAsync(root + "/claims", new { }, "synthetic-policy-slot");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        string path = created.Headers.Location!.OriginalString;
        string original = created.Headers.ETag!.Tag;

        using HttpResponseMessage foreign = await outsider.PutIfMatchAsync(path + "/policy-slot", new { policySlot = first }, original);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage absent = await broker.PutIfMatchAsync(path + "/policy-slot", new { policySlot = next }, original);
        await AssertProblemAsync(absent, HttpStatusCode.Conflict, "policy_slot_unavailable");
        using HttpResponseMessage selected = await broker.PutIfMatchAsync(path + "/policy-slot", new { policySlot = first }, original);
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        Assert.Equal(first.side, (await ReadBodyAsync(selected)).GetProperty("policySlot").GetProperty("side").GetString());

        using HttpResponseMessage stale = await broker.PutIfMatchAsync(path + "/policy-slot", new { policySlot = first }, original);
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");
        using HttpResponseMessage replaced = await broker.PutIfMatchAsync(root + "/insurance-policies",
            new { policies = new[] { next } }, policies.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        using HttpResponseMessage readiness = await broker.GetAsync(path + "/submission-readiness", Cancel);
        var blockers = (await ReadBodyAsync(readiness)).GetProperty("blockers").EnumerateArray().Select(x => x.GetString()).ToArray();
        Assert.Contains("policy_slot_unavailable", blockers);
        Assert.Contains("coverage_evidence_unavailable", blockers);
        Assert.Equal(selected.Headers.ETag, readiness.Headers.ETag);

        using HttpResponseMessage reselected = await broker.PutIfMatchAsync(path + "/policy-slot",
            new { policySlot = next }, selected.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, reselected.StatusCode);
        using HttpResponseMessage edited = await broker.PutIfMatchAsync(path, new { claimKind = "Financial" },
            reselected.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        Assert.Equal(next.coverage, (await ReadBodyAsync(edited)).GetProperty("policySlot").GetProperty("coverage").GetString());
        using HttpResponseMessage cleared = await broker.PutIfMatchAsync(path + "/policy-slot",
            new { policySlot = (object?)null }, edited.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.False((await ReadBodyAsync(cleared)).TryGetProperty("policySlot", out _));
        Assert.Equal(3, (await data.AuditAsync(data.A)).Count(x => x.ActionCode == "ClaimDraft.SetPolicySlot"));
    }

    [Fact]
    public async Task BrokerCanKeepMultipleDrafts_WithTenantIsolationVersionChecksAndAtomicAudit()
    {
        string connectionString = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connectionString);
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString));
        foreach (SeededTenant tenant in new[] { data.A, data.B })
        {
            await data.GrantRoleAsync(tenant.Broker, RoleTypes.Broker, TenantOperations.ReadClaimDrafts, TenantOperations.ManageClaimDrafts);
            await data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET State = 'Open' WHERE CaseId = @id", tenant.CaseId);
        }

        using HttpClient broker = await SignInAsync(host, data.A);
        using HttpClient outsider = await SignInAsync(host, data.B);
        string collection = $"/api/cases/{data.A.CaseId}/claims";
        const string Key = "synthetic-create-claim-1";
        using HttpResponseMessage created = await broker.PostWithKeyAsync(collection, new { }, Key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        string version = created.Headers.ETag!.Tag;
        string path = created.Headers.Location!.OriginalString;

        using HttpResponseMessage foreign = await outsider.GetAsync(path, Cancel);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage foreignList = await outsider.GetAsync(collection, Cancel);
        await AssertProblemAsync(foreignList, HttpStatusCode.NotFound, "resource_unavailable");
        string destination = path + "/referral-destination";
        using HttpResponseMessage foreignOptions = await outsider.GetAsync(destination, Cancel);
        await AssertProblemAsync(foreignOptions, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage options = await broker.GetAsync(destination, Cancel);
        Assert.Equal(HttpStatusCode.OK, options.StatusCode);
        Assert.Equal(version, options.Headers.ETag!.Tag);
        Assert.Empty((await ReadBodyAsync(options)).GetProperty("availableInsurers").EnumerateArray());
        using HttpResponseMessage unverified = await broker.PutIfMatchAsync(destination,
            new { insurerOrganizationId = data.B.Broker.OrganizationId }, version);
        await AssertProblemAsync(unverified, HttpStatusCode.Conflict, "insurer_relationship_unavailable");
        using HttpResponseMessage noSuchParty = await broker.PutIfMatchAsync(path,
            new { claimKind = "Financial", recipientPartyId = Guid.NewGuid() }, version);
        await AssertProblemAsync(noSuchParty, HttpStatusCode.BadRequest, "invalid_request");
        using HttpResponseMessage noSuchReport = await broker.PutIfMatchAsync(path,
            new { claimKind = "Financial", assessmentAssignmentId = Guid.NewGuid(), assessmentReportVersion = 1 }, version);
        await AssertProblemAsync(noSuchReport, HttpStatusCode.BadRequest, "invalid_request");

        using HttpResponseMessage updated = await broker.PutIfMatchAsync(path, new { claimKind = "Financial" }, version);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.NotEqual(version, updated.Headers.ETag!.Tag);
        using HttpResponseMessage readiness = await broker.GetAsync(path + "/submission-readiness", Cancel);
        Assert.Equal(HttpStatusCode.OK, readiness.StatusCode);
        Assert.Equal(updated.Headers.ETag, readiness.Headers.ETag);
        Assert.Equal(
            ["insurer_required", "recipient_required", "approved_report_required", "claim_items_required",
                "policy_slot_required", "coverage_evidence_unavailable", "eligible_claim_items_unavailable"],
            (await ReadBodyAsync(readiness)).GetProperty("blockers").EnumerateArray().Select(x => x.GetString()));
        using HttpResponseMessage foreignReadiness = await outsider.GetAsync(path + "/submission-readiness", Cancel);
        await AssertProblemAsync(foreignReadiness, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage stale = await broker.PutIfMatchAsync(path, new { claimKind = "Bodily" }, version);
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");

        using HttpResponseMessage replayed = await broker.PostWithKeyAsync(collection, new { }, Key);
        Assert.Equal(HttpStatusCode.Created, replayed.StatusCode);
        Assert.Equal(path, replayed.Headers.Location!.OriginalString);
        Assert.Equal(version, replayed.Headers.ETag!.Tag);
        Assert.Equal("true", Assert.Single(replayed.Headers.GetValues("Idempotency-Replayed")));
        Assert.Equal(await created.Content.ReadAsStringAsync(Cancel), await replayed.Content.ReadAsStringAsync(Cancel));

        using HttpResponseMessage second = await broker.PostWithKeyAsync(collection, new { }, "synthetic-create-claim-2");
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.NotEqual(path, second.Headers.Location!.OriginalString);
        using HttpResponseMessage list = await broker.GetAsync(collection, Cancel);
        var claimList = await ReadBodyAsync(list);
        Assert.Equal(2, claimList.GetProperty("items").GetArrayLength());
        Assert.All(claimList.GetProperty("items").EnumerateArray(),
            item => Assert.Equal(1, item.GetProperty("versionNumber").GetInt32()));
        Assert.True(claimList.GetProperty("permissions").GetProperty("manage").GetBoolean());
        Assert.False(claimList.GetProperty("permissions").GetProperty("submit").GetBoolean());
        using HttpResponseMessage detail = await broker.GetAsync(path, Cancel);
        Assert.Equal(updated.Headers.ETag, detail.Headers.ETag);
        Assert.Equal("Financial", (await ReadBodyAsync(detail)).GetProperty("claimKind").GetString());

        string itemsPath = path + "/items";
        using HttpResponseMessage foreignItems = await outsider.GetAsync(itemsPath, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, foreignItems.StatusCode);
        using HttpResponseMessage newItem = await broker.PutIfMatchAsync(itemsPath,
            new { items = new[] { new { description = "Synthetic proposed damage" } } }, updated.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, newItem.StatusCode);
        Guid itemId = Assert.Single((await ReadBodyAsync(newItem)).GetProperty("items").EnumerateArray())
            .GetProperty("itemId").GetGuid();
        using HttpResponseMessage items = await broker.GetAsync(itemsPath, Cancel);
        Assert.Equal(newItem.Headers.ETag, items.Headers.ETag);
        Assert.Equal(itemId, Assert.Single((await ReadBodyAsync(items)).GetProperty("items").EnumerateArray()).GetProperty("itemId").GetGuid());
        using HttpResponseMessage oldTag = await broker.PutIfMatchAsync(itemsPath, new { items = Array.Empty<object>() },
            updated.Headers.ETag!.Tag);
        await AssertProblemAsync(oldTag, HttpStatusCode.PreconditionFailed, "stale_version");
        using HttpResponseMessage itemsReadiness = await broker.GetAsync(path + "/submission-readiness", Cancel);
        var itemBlockers = (await ReadBodyAsync(itemsReadiness)).GetProperty("blockers").EnumerateArray().Select(x => x.GetString());
        Assert.DoesNotContain("claim_items_required", itemBlockers);
        Assert.Contains("eligible_claim_items_unavailable", itemBlockers);
        await data.GrantRoleAsync(data.A.Broker, RoleTypes.Broker, TenantOperations.CancelClaimDrafts);
        using HttpResponseMessage cancellation = await broker.PostWithHeaderIfMatchAsync(path + "/cancel",
            new { reason = "Synthetic cancellation attempt" }, newItem.Headers.ETag!.Tag);
        await AssertProblemAsync(cancellation, HttpStatusCode.Forbidden, "claim_cancellation_evidence_required");
        using HttpResponseMessage stillDraft = await broker.GetAsync(path, Cancel);
        Assert.Equal("Draft", (await ReadBodyAsync(stillDraft)).GetProperty("state").GetString());

        Assert.Equal(2, (await data.AuditAsync(data.A)).Count(x => x.ActionCode == "ClaimDraft.Create"));
        Assert.Single(await data.AuditAsync(data.A), x => x.ActionCode == "ClaimDraft.Update");
        Assert.Single(await data.OutboxAsync(data.A), x => x.EventType == "ClaimDraftUpdated");
        await data.RevokeRolesAsync(data.A.Broker);
        await data.GrantRoleAsync(data.A.Broker, RoleTypes.Operator, TenantOperations.ReadClaimDrafts, TenantOperations.ManageClaimDrafts);
        using HttpResponseMessage denied = await broker.GetAsync(path, Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "permission_denied");
    }

    private static Task<HttpClient> SignInAsync(ApiTestHost host, SeededTenant tenant) => host.SignedInAsync(
        tenant.Broker.AccountId, tenant.Broker.MembershipId, tenant.Broker.OrganizationId);
}
