using System.Net;
using System.Data.Common;
using System.Buffers.Text;
using System.Net.Http.Json;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Clm.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlClaimReviewCycleTests(SqlSchemaFixture schema)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ResponseObjectionAndRevisionStayBoundToTheOriginalInsurerAndVersion()
    {
        string connectionString = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connectionString);
        Guid insurerId = Guid.NewGuid();
        Guid membershipId = Guid.NewGuid();
        Guid pendingRelationId = Guid.NewGuid();
        Guid recipient = Guid.NewGuid();
        Guid otherRecipient = Guid.NewGuid();
        try
        {
            Guid requestId = Guid.NewGuid();
            Guid referralId = await SeedReferralAsync(connectionString, data, insurerId, membershipId, requestId);
            await data.GrantRoleAsync(new Broker(data.B.Broker.AccountId, insurerId, Guid.Empty, membershipId),
                RoleTypes.InsuranceClaimsOperator, TenantOperations.ReadInsurerClaimReferrals,
                TenantOperations.StartInsurerClaimReviews, TenantOperations.RespondToInsurerClaimReferrals,
                TenantOperations.ApproveInsurerClaimAmounts);
            await data.GrantRoleAsync(new Broker(data.B.Broker.AccountId, insurerId, Guid.Empty, membershipId),
                RoleTypes.InsuranceCompanyAdmin, TenantOperations.ReadRelationships, TenantOperations.ApproveRelationships);
            await data.GrantRoleAsync(data.A.Broker, RoleTypes.BrokerageAdmin, TenantOperations.ReadRelationships,
                TenantOperations.ApproveRelationships);
            await data.GrantRoleAsync(data.B.Broker, RoleTypes.BrokerageAdmin, TenantOperations.ReadRelationships,
                TenantOperations.ApproveRelationships);
            await data.GrantRoleAsync(data.A.Broker, RoleTypes.Broker, TenantOperations.ReadClaimDrafts,
                TenantOperations.ReviseClaimRequests, TenantOperations.RegisterClaimObjections, TenantOperations.ReadClaimFinancials,
                TenantOperations.ReportUnverifiedExternalPayments, TenantOperations.ReviewClaimObjections,
                TenantOperations.RecordClaimDisposition, TenantOperations.CreateClaimReplacements, TenantOperations.SubmitClaimRequests,
                TenantOperations.RecordVerifiedExternalPayment);

            await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString)
            {
                ConfigureServices = services =>
                {
                    services.AddSingleton<IFreshMfaEvidence, TestActionProof>();
                    services.AddSingleton<IApprovedAmountEvidence>(new TestAmountEvidence(recipient, otherRecipient));
                    services.AddSingleton<ICurrentRecipientEvidence, TestCurrentShare>();
                    services.AddSingleton<IVerifiedExternalPaymentEvidence, TestVerifiedReceiptEvidence>();
                    services.AddSingleton<IClaimDispositionEvidence, TestDispositionEvidence>();
                    services.AddSingleton<IRelationshipApprovalEvidence>(new TestRelationshipEvidence(pendingRelationId));
                },
            });
            using HttpClient carrier = await host.SignedInAsync(data.B.Broker.AccountId, membershipId, insurerId);
            var owner = data.A.Broker;
            using HttpClient broker = await host.SignedInAsync(owner.AccountId, owner.MembershipId, owner.OrganizationId);
            var otherBroker = data.B.Broker;
            using HttpClient unrelated = await host.SignedInAsync(otherBroker.AccountId, otherBroker.MembershipId, otherBroker.OrganizationId);
            using HttpResponseMessage asBroker = await broker.GetAsync("/api/organization/relationships", Cancel);
            using HttpResponseMessage asInsurer = await carrier.GetAsync("/api/insurer/organization-relationships", Cancel);
            using HttpResponseMessage asUnrelated = await unrelated.GetAsync("/api/organization/relationships", Cancel);
            asBroker.EnsureSuccessStatusCode();
            asInsurer.EnsureSuccessStatusCode();
            asUnrelated.EnsureSuccessStatusCode();
            var brokerRelation = Assert.Single((await ReadBodyAsync(asBroker)).GetProperty("items").EnumerateArray());
            var insurerRelation = Assert.Single((await ReadBodyAsync(asInsurer)).GetProperty("items").EnumerateArray());
            Assert.Equal(insurerId, brokerRelation.GetProperty("counterpartyOrganizationId").GetGuid());
            Assert.Equal(owner.OrganizationId, insurerRelation.GetProperty("counterpartyOrganizationId").GetGuid());
            Assert.Equal("Approved", insurerRelation.GetProperty("brokerageDecision").GetString());
            Assert.Empty((await ReadBodyAsync(asUnrelated)).GetProperty("items").EnumerateArray());
            string path = $"/api/insurer/claim-referrals/{referralId}";
            using HttpResponseMessage initial = await carrier.GetAsync(path, Cancel);
            Assert.Equal(HttpStatusCode.OK, initial.StatusCode);
            var permissions = (await ReadBodyAsync(initial)).GetProperty("permissions");
            Assert.True(permissions.GetProperty("startReview").GetBoolean());
            Assert.False(permissions.GetProperty("respond").GetBoolean());
            Assert.False(permissions.GetProperty("approveInitialAmount").GetBoolean());
            using HttpResponseMessage privateCaseFile = await carrier.GetAsync(
                $"/api/cases/{data.A.CaseId}/attachments/{data.A.DocumentId}/content", Cancel);
            Assert.Contains(privateCaseFile.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound });
            using HttpResponseMessage review = await carrier.PostWithHeaderIfMatchAsync(path + "/review",
                new { claimVersionNumber = 1 }, initial.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, review.StatusCode);
            using HttpResponseMessage stale = await carrier.PostWithHeaderIfMatchAsync(path + "/response",
                new { claimVersionNumber = 1, outcome = "RequiresCorrection", reason = "Synthetic correction" },
                initial.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
            using HttpResponseMessage response = await carrier.PostWithHeaderIfMatchAsync(path + "/response",
                new { claimVersionNumber = 1, outcome = "RequiresCorrection", reason = "Synthetic correction" },
                review.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            using HttpResponseMessage report = await carrier.GetAsync("/api/insurer/reports/referrals?state=RequiresCorrection", Cancel);
            Assert.Equal(HttpStatusCode.OK, report.StatusCode);
            var reportData = await ReadBodyAsync(report);
            var referralRow = Assert.Single(reportData.GetProperty("items").EnumerateArray());
            Assert.Equal(referralId, referralRow.GetProperty("id").GetGuid());
            Assert.Equal(System.Text.Json.JsonValueKind.Null, referralRow.GetProperty("ownerTenantId").ValueKind);
            Assert.False(referralRow.TryGetProperty("caseId", out _));
            Assert.Equal(1, Assert.Single(reportData.GetProperty("counts").EnumerateArray()).GetProperty("count").GetInt64());
            using HttpResponseMessage forbiddenReport = await unrelated.GetAsync("/api/insurer/reports/referrals", Cancel);
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenReport.StatusCode);

            string claim = $"/api/cases/{data.A.CaseId}/claims/{requestId}";
            var replacementInput = new { reason = "Synthetic wrong destination" };
            const string ReplacementKey = "synthetic-claim-replacement";
            broker.DefaultRequestHeaders.Add("If-Match", response.Headers.ETag!.Tag);
            using HttpResponseMessage replacement = await broker.PostWithKeyAsync(claim + "/replacement", replacementInput, ReplacementKey);
            Assert.Equal(HttpStatusCode.Created, replacement.StatusCode);
            var createdReplacement = await ReadBodyAsync(replacement);
            Assert.Equal(requestId, createdReplacement.GetProperty("replacesRequestId").GetGuid());
            Assert.NotEqual(requestId, createdReplacement.GetProperty("requestId").GetGuid());
            using HttpResponseMessage replayReplacement = await broker.PostWithKeyAsync(claim + "/replacement", replacementInput, ReplacementKey);
            Assert.Equal(replacement.Headers.Location, replayReplacement.Headers.Location);
            Assert.Equal("true", Assert.Single(replayReplacement.Headers.GetValues("Idempotency-Replayed")));
            using HttpResponseMessage invalidReplay = await broker.PostWithKeyAsync(claim + "/replacement",
                new { reason = "Synthetic different reason" }, ReplacementKey);
            await AssertProblemAsync(invalidReplay, HttpStatusCode.Conflict, "idempotency_conflict");
            broker.DefaultRequestHeaders.Remove("If-Match");

            using HttpResponseMessage cannotRefer = await broker.PostIfMatchAsync(replacement.Headers.Location + "/submit", replacement.Headers.ETag!.Tag);
            await AssertProblemAsync(cannotRefer, HttpStatusCode.Conflict, "replacement_original_disposition_pending");
            using HttpResponseMessage objection = await broker.PostWithHeaderIfMatchAsync(claim + "/responses/1/objections",
                new { reason = "Synthetic internal objection" }, response.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.Created, objection.StatusCode);
            Guid objectionId = (await ReadBodyAsync(objection)).GetProperty("objectionId").GetGuid();
            string reviewPath = $"{claim}/responses/1/objections/{objectionId}/reviews";
            using HttpResponseMessage internalReview = await broker.PostWithHeaderIfMatchAsync(reviewPath,
                new { state = "UnderReview", reason = "Synthetic internal review" }, objection.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, internalReview.StatusCode);
            using HttpResponseMessage reviewHistory = await broker.GetAsync(reviewPath, Cancel);
            Assert.Equal("UnderReview", Assert.Single((await ReadBodyAsync(reviewHistory))
                .GetProperty("items").EnumerateArray()).GetProperty("state").GetString());
            using HttpResponseMessage objections = await broker.GetAsync(claim + "/responses/1/objections", Cancel);
            Assert.Equal("UnderReview", Assert.Single((await ReadBodyAsync(objections))
                .GetProperty("items").EnumerateArray()).GetProperty("state").GetString());
            using HttpResponseMessage determination = await broker.PostWithHeaderIfMatchAsync(reviewPath,
                new { state = "Resolved", reason = "Synthetic determination", evidenceDocumentId = data.A.DocumentId,
                    evidenceVersionId = Guid.NewGuid() }, internalReview.Headers.ETag!.Tag);
            await AssertProblemAsync(determination, HttpStatusCode.Conflict, "objection_evidence_unavailable");
            using HttpResponseMessage readiness = await broker.GetAsync($"/api/cases/{data.A.CaseId}/closure-readiness", Cancel);
            Assert.Contains("claim_objection_pending", (await ReadBodyAsync(readiness))
                .GetProperty("blockers").EnumerateArray().Select(x => x.GetString()));
            using HttpResponseMessage revised = await broker.PostWithHeaderIfMatchAsync(claim + "/revise",
                new { reason = "Synthetic revision" }, internalReview.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, revised.StatusCode);
            var body = await ReadBodyAsync(revised);
            Assert.Equal(2, body.GetProperty("versionNumber").GetInt32());
            Assert.Equal(insurerId, body.GetProperty("insurerOrganizationId").GetGuid());
            using HttpResponseMessage preserved = await broker.GetAsync(claim + "/responses/1", Cancel);
            Assert.Equal("Synthetic correction", (await ReadBodyAsync(preserved)).GetProperty("reason").GetString());
            using HttpResponseMessage old = await carrier.GetAsync(path, Cancel);
            var oldReferral = await ReadBodyAsync(old);
            Assert.Equal("RequiresCorrection", oldReferral.GetProperty("state").GetString());
            Assert.Equal(1, oldReferral.GetProperty("claimVersionNumber").GetInt32());
            Assert.Equal("Synthetic correction", oldReferral.GetProperty("history")[1].GetProperty("reason").GetString());
            Assert.False(oldReferral.GetProperty("permissions").GetProperty("respond").GetBoolean());

            var receipt = await MarkReceiptAvailableAsync(connectionString, data.A);
            var cancellation = new { outcome = "Cancelled", reason = "Synthetic cancellation",
                evidenceDocumentId = data.A.DocumentId, evidenceVersionId = receipt };
            using HttpResponseMessage blockedByObjection = await broker.PostWithHeaderIfMatchAsync(claim + "/disposition",
                cancellation, revised.Headers.ETag!.Tag);
            await AssertProblemAsync(blockedByObjection, HttpStatusCode.Conflict, "claim_disposition_blocked");

            Guid withdrawnId = Guid.NewGuid();
            Guid withdrawnReferral = await SeedClaimAsync(connectionString, data.A, insurerId,
                await FindRelationshipAsync(connectionString, insurerId), withdrawnId);
            string withdrawnPath = $"/api/cases/{data.A.CaseId}/claims/{withdrawnId}";
            using HttpResponseMessage withdrawnBefore = await carrier.GetAsync($"/api/insurer/claim-referrals/{withdrawnReferral}", Cancel);
            withdrawnBefore.EnsureSuccessStatusCode();
            using HttpResponseMessage invalidEvidence = await broker.PostWithHeaderIfMatchAsync(withdrawnPath + "/disposition",
                cancellation with { evidenceVersionId = Guid.NewGuid() }, withdrawnBefore.Headers.ETag!.Tag);
            await AssertProblemAsync(invalidEvidence, HttpStatusCode.Conflict, "claim_disposition_evidence_unavailable");
            using HttpResponseMessage withdrawn = await broker.PostWithHeaderIfMatchAsync(withdrawnPath + "/disposition",
                cancellation, withdrawnBefore.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, withdrawn.StatusCode);
            Assert.Equal("Cancelled", (await ReadBodyAsync(withdrawn)).GetProperty("outcome").GetString());
            using HttpResponseMessage latestWithdrawn = await broker.GetAsync(withdrawnPath, Cancel);
            Assert.Equal("Cancelled", (await ReadBodyAsync(latestWithdrawn)).GetProperty("state").GetString());
            using HttpResponseMessage lateReview = await carrier.PostWithHeaderIfMatchAsync(
                $"/api/insurer/claim-referrals/{withdrawnReferral}/review", new { claimVersionNumber = 1 }, withdrawn.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.Conflict, lateReview.StatusCode);

            string reportPath = claim + "/payments/unverified";
            string reportTag = revised.Headers.ETag!.Tag;
            var payment = new
            {
                amountRials = "1000", paymentDate = "2026-01-01", payerOrganizationId = insurerId,
                receiptDocumentId = data.A.DocumentId, receiptVersionId = receipt, reason = "Synthetic payment assertion",
            };
            const string ReportKey = "synthetic-unverified-payment";
            using HttpResponseMessage reported = await PostPaymentAsync(broker, reportPath, payment, reportTag, ReportKey);
            Assert.Equal(HttpStatusCode.Created, reported.StatusCode);
            using HttpResponseMessage replay = await PostPaymentAsync(broker, reportPath, payment, reportTag, ReportKey);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
            Assert.Equal((await ReadBodyAsync(reported)).GetProperty("paymentId").GetGuid(),
                (await ReadBodyAsync(replay)).GetProperty("paymentId").GetGuid());
            using HttpResponseMessage financial = await broker.GetAsync(claim + "/financial-summary", Cancel);
            Assert.Equal("0", (await ReadBodyAsync(financial)).GetProperty("paidAmountRials").GetString());

            Guid acceptedRequest = Guid.NewGuid();
            Guid acceptedReferral = await SeedClaimAsync(connectionString, data.A, insurerId,
                await FindRelationshipAsync(connectionString, insurerId), acceptedRequest);
            string acceptedPath = $"/api/insurer/claim-referrals/{acceptedReferral}";
            using HttpResponseMessage newReferral = await carrier.GetAsync(acceptedPath, Cancel);
            using HttpResponseMessage began = await carrier.PostWithHeaderIfMatchAsync(acceptedPath + "/review",
                new { claimVersionNumber = 1 }, newReferral.Headers.ETag!.Tag);
            using HttpResponseMessage accepted = await carrier.PostWithHeaderIfMatchAsync(acceptedPath + "/response",
                new { claimVersionNumber = 1, outcome = "Accepted" }, began.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

            var decision = new { claimVersionNumber = 1, amountRials = "0", evidenceDocumentId = data.A.DocumentId,
                evidenceVersionId = receipt };
            using HttpResponseMessage approved = await carrier.PostWithHeaderIfMatchAsync(acceptedPath + "/approved-amount",
                decision, accepted.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
            using HttpResponseMessage secondDecision = await carrier.PostWithHeaderIfMatchAsync(acceptedPath + "/approved-amount",
                decision, approved.Headers.ETag!.Tag);
            await AssertProblemAsync(secondDecision, HttpStatusCode.Conflict, "approved_amount_already_recorded");
            using HttpResponseMessage knownZero = await broker.GetAsync(
                $"/api/cases/{data.A.CaseId}/claims/{acceptedRequest}/financial-summary", Cancel);
            Assert.Equal("0", (await ReadBodyAsync(knownZero)).GetProperty("approvedAmountRials").GetString());
            string dispositionPath = $"/api/cases/{data.A.CaseId}/claims/{acceptedRequest}/disposition";
            var closure = new { reason = "Synthetic zero-approved disposition", evidenceDocumentId = data.A.DocumentId,
                evidenceVersionId = receipt };
            using HttpResponseMessage disposition = await broker.PostWithHeaderIfMatchAsync(dispositionPath, closure, approved.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, disposition.StatusCode);
            Assert.Equal("ZeroApproved", (await ReadBodyAsync(disposition)).GetProperty("outcome").GetString());
            using HttpResponseMessage duplicate = await broker.PostWithHeaderIfMatchAsync(dispositionPath, closure, disposition.Headers.ETag!.Tag);
            await AssertProblemAsync(duplicate, HttpStatusCode.Conflict, "claim_already_disposed");
            using HttpResponseMessage read = await broker.GetAsync(dispositionPath, Cancel);
            Assert.Equal(receipt, (await ReadBodyAsync(read)).GetProperty("evidenceVersionId").GetGuid());


            await using (var cases = CaseDbContext.Create(connectionString, TestTenant.For(owner.TenantId)))
            {
                cases.CaseParties.Add(new CaseParty
                {
                    OwnerTenantId = owner.TenantId, CaseId = data.A.CaseId, PartyId = recipient, Position = 1,
                });
                cases.CaseParties.Add(new CaseParty
                {
                    OwnerTenantId = owner.TenantId, CaseId = data.A.CaseId, PartyId = otherRecipient, Position = 2,
                });
                await cases.SaveChangesAsync(Cancel);
            }
            var activeRelation = await FindRelationshipAsync(connectionString, insurerId);
            (string firstPath, string firstTag) = await OpenPayableClaimAsync("25");
            (string secondPath, string secondTag) = await OpenPayableClaimAsync("50");
            var verifiedInput = new
            {
                recipientPartyId = recipient, amountRials = "40", paymentDate = "2026-01-01",
                receiptDocumentId = data.A.DocumentId, receiptVersionId = receipt,
            };
            string firstPaymentPath = firstPath + "/payments/verified";
            using HttpResponseMessage wrongClaimVersion = await PostPaymentAsync(
                broker, firstPaymentPath, verifiedInput, reportTag, "synthetic-stale-payment");
            await AssertProblemAsync(wrongClaimVersion, HttpStatusCode.PreconditionFailed, "stale_version");

            var attempts = await Task.WhenAll(
                PostPaymentAsync(broker, firstPaymentPath, verifiedInput, firstTag, "synthetic-held-receipt"),
                PostPaymentAsync(broker, firstPaymentPath, verifiedInput, firstTag, "synthetic-held-receipt"));
            using HttpResponseMessage heldFirst = attempts[0];
            using HttpResponseMessage heldSecond = attempts[1];
            foreach (HttpResponseMessage attempt in attempts)
            {
                Assert.True(attempt.StatusCode == HttpStatusCode.Created,
                    $"Expected HTTP 201 from verified payment, got {(int)attempt.StatusCode}: {await attempt.Content.ReadAsStringAsync(Cancel)}");
            }
            Assert.Single(attempts, attempt => attempt.Headers.Contains("Idempotency-Replayed"));
            var firstBody = await ReadBodyAsync(heldFirst);
            Assert.Equal("Discrepancy", firstBody.GetProperty("state").GetString());
            Assert.Equal(firstBody.GetProperty("paymentId").GetGuid(),
                (await ReadBodyAsync(heldSecond)).GetProperty("paymentId").GetGuid());

            using var unauthorizedRecipient = await PostPaymentAsync(broker, secondPath + "/payments/verified",
                verifiedInput with { recipientPartyId = Guid.NewGuid() }, secondTag, "synthetic-unknown-share");
            await AssertProblemAsync(unauthorizedRecipient, HttpStatusCode.Conflict, "approved_payment_basis_required");
            using var shares = await broker.GetAsync(secondPath + "/financial-summary", Cancel);
            var balances = (await ReadBodyAsync(shares)).GetProperty("allocations").EnumerateArray().ToArray();
            Assert.Equal(2, balances.Length);
            Assert.Contains(balances, x => x.GetProperty("partyId").GetGuid() == otherRecipient &&
                x.GetProperty("balanceRials").GetString() == "10");
            // The second claim could otherwise absorb 40 rials, but this receipt already has a recorded identity.
            using HttpResponseMessage duplicateReceipt = await PostPaymentAsync(broker, secondPath + "/payments/verified",
                verifiedInput, secondTag, "synthetic-second-claim-receipt");
            Assert.Equal(HttpStatusCode.Created, duplicateReceipt.StatusCode);
            Assert.Equal("Discrepancy", (await ReadBodyAsync(duplicateReceipt)).GetProperty("state").GetString());
            foreach (string payableClaim in new[] { firstPath, secondPath })
            {
                using HttpResponseMessage position = await broker.GetAsync(payableClaim + "/financial-summary", Cancel);
                Assert.Equal(HttpStatusCode.OK, position.StatusCode);
                Assert.Equal("0", (await ReadBodyAsync(position)).GetProperty("paidAmountRials").GetString());
            }
            await using (var payments = ClmDbContext.Create(connectionString, TestTenant.For(owner.TenantId)))
            {
                var identity = Assert.Single(await payments.Payments.Where(x => x.PayerOrganizationId == insurerId
                    && x.VerifiedExternalReferenceKey != null).ToListAsync(Cancel));
                Assert.Equal(firstBody.GetProperty("paymentId").GetGuid(), identity.PaymentId);
            }

            var proposal = new OrganizationRelationship
            {
                OrganizationRelationshipId = pendingRelationId, BrokerageOrganizationId = otherBroker.OrganizationId,
                InsurerOrganizationId = insurerId, ProposalVersionId = Guid.NewGuid(), RelationshipState = "Pending",
            };
            await using (OrgDbContext org = OrgDbContext.Create(connectionString))
            {
                org.OrganizationRelationships.Add(proposal);
                await org.SaveChangesAsync(Cancel);
            }
            string originalTag = $"\"{Base64Url.EncodeToString(proposal.RowVersion)}\"";
            string forBroker = $"/api/organization/relationships/{pendingRelationId}/approve";
            string forInsurer = $"/api/insurer/organization-relationships/{pendingRelationId}/approve";
            using HttpResponseMessage outOfScope = await broker.PostIfMatchAsync(forBroker, originalTag);
            await AssertProblemAsync(outOfScope, HttpStatusCode.NotFound, "resource_unavailable");
            using HttpResponseMessage firstApproval = await unrelated.PostIfMatchAsync(forBroker, originalTag);
            Assert.Equal(HttpStatusCode.OK, firstApproval.StatusCode);
            Assert.Equal("Pending", (await ReadBodyAsync(firstApproval)).GetProperty("recordedState").GetString());
            using HttpResponseMessage staleApproval = await carrier.PostIfMatchAsync(forInsurer, originalTag);
            await AssertProblemAsync(staleApproval, HttpStatusCode.PreconditionFailed, "stale_version");
            using HttpResponseMessage secondApproval = await carrier.PostIfMatchAsync(forInsurer, firstApproval.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, secondApproval.StatusCode);
            Assert.Equal("Active", (await ReadBodyAsync(secondApproval)).GetProperty("recordedState").GetString());

            async Task<(string Path, string Version)> OpenPayableClaimAsync(string approvedRials)
            {
                Guid payableId = Guid.NewGuid();
                Guid coveredReferral = await SeedClaimAsync(connectionString, data.A, insurerId, activeRelation, payableId, recipient);
                string carrierPath = $"/api/insurer/claim-referrals/{coveredReferral}";
                using HttpResponseMessage details = await carrier.GetAsync(carrierPath, Cancel);
                Assert.Equal(HttpStatusCode.OK, details.StatusCode);
                using HttpResponseMessage started = await carrier.PostWithHeaderIfMatchAsync(carrierPath + "/review",
                    new { claimVersionNumber = 1 }, details.Headers.ETag!.Tag);
                Assert.Equal(HttpStatusCode.OK, started.StatusCode);
                using HttpResponseMessage responded = await carrier.PostWithHeaderIfMatchAsync(carrierPath + "/response",
                    new { claimVersionNumber = 1, outcome = "Accepted" }, started.Headers.ETag!.Tag);
                Assert.Equal(HttpStatusCode.OK, responded.StatusCode);
                using HttpResponseMessage amount = await carrier.PostWithHeaderIfMatchAsync(carrierPath + "/approved-amount",
                    decision with { amountRials = approvedRials }, responded.Headers.ETag!.Tag);
                Assert.Equal(HttpStatusCode.OK, amount.StatusCode);
                return ($"/api/cases/{data.A.CaseId}/claims/{payableId}", amount.Headers.ETag!.Tag);
            }
        }
        finally
        {
            await using var connection = new Microsoft.Data.SqlClient.SqlConnection(connectionString);
            await connection.OpenAsync(CancellationToken.None);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                DELETE o FROM dbo.Clm_ClaimObjectionReview o JOIN dbo.Clm_ClaimReferral r ON r.ReferralId = o.ReferralId WHERE r.InsurerOrganizationId = @insurer;
                DELETE o FROM dbo.Clm_ClaimObjection o JOIN dbo.Clm_ClaimReferral r ON r.ReferralId = o.ReferralId WHERE r.InsurerOrganizationId = @insurer;
                DELETE d FROM dbo.Clm_ClaimPaymentDiscrepancy d JOIN dbo.Clm_ClaimPayment p
                    ON p.OwnerTenantId = d.OwnerTenantId AND p.CaseId = d.CaseId AND p.RequestId = d.RequestId AND p.PaymentId = d.PaymentId
                    WHERE p.PayerOrganizationId = @insurer;
                DELETE v FROM dbo.Clm_ClaimPaymentVersion v JOIN dbo.Clm_ClaimPayment p
                    ON p.OwnerTenantId = v.OwnerTenantId AND p.CaseId = v.CaseId AND p.RequestId = v.RequestId AND p.PaymentId = v.PaymentId
                    WHERE p.PayerOrganizationId = @insurer;
                DELETE dbo.Clm_ClaimPayment WHERE PayerOrganizationId = @insurer;
                DELETE s FROM dbo.Clm_RecipientAllocation s JOIN dbo.Clm_ClaimReferral r
                    ON s.OwnerTenantId = r.OwnerTenantId AND s.CaseId = r.CaseId AND s.RequestId = r.RequestId
                    WHERE r.InsurerOrganizationId = @insurer;
                DELETE a FROM dbo.Clm_ClaimAmountDecision a JOIN dbo.Clm_ClaimReferral r ON r.ReferralId = a.ReferralId
                    WHERE r.InsurerOrganizationId = @insurer;
                DELETE e FROM dbo.Clm_ClaimReviewEvent e JOIN dbo.Clm_ClaimReferral r ON r.ReferralId = e.ReferralId WHERE r.InsurerOrganizationId = @insurer;
                DELETE dbo.Clm_ClaimReferral WHERE InsurerOrganizationId = @insurer;
                UPDATE dbo.Clm_ClaimVersion SET InsurerOrganizationId = NULL WHERE InsurerOrganizationId = @insurer;
                DELETE dbo.Iam_ReferenceSession WHERE ActingOrganizationId = @insurer;
                DELETE dbo.Org_RelationshipApproval WHERE InsurerOrganizationId = @insurer;
                DELETE dbo.Org_OrganizationRelationship WHERE InsurerOrganizationId = @insurer;
                DELETE dbo.Org_MembershipRoleGrant WHERE OrganizationId = @insurer;
                DELETE dbo.Org_RolePermission WHERE OrganizationId = @insurer;
                DELETE dbo.Org_OrganizationRole WHERE OrganizationId = @insurer;
                DELETE dbo.Org_Permission WHERE OrganizationId = @insurer;
                DELETE dbo.Org_Membership WHERE OrganizationId = @insurer;
                DELETE dbo.Org_Organization WHERE OrganizationId = @insurer;
                """;
            command.Parameters.AddWithValue("@insurer", insurerId);
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static async Task<HttpResponseMessage> PostPaymentAsync(
        HttpClient client, string path, object body, string etag, string key)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.IfMatch.ParseAdd(etag);
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request, Cancel);
    }

    private static async Task<Guid> MarkReceiptAvailableAsync(string connectionString, SeededTenant owner)
    {
        await using DocDbContext doc = DocDbContext.Create(connectionString, TestTenant.For(owner.Broker.TenantId));
        FileObject file = await doc.FileObjects.SingleAsync(x => x.FileId == owner.FileId, Cancel);
        file.AvailabilityState = "Available";
        file.ByteLength = 100;
        file.ValidatedMediaType = "application/pdf";
        file.ContentSha256 = System.Security.Cryptography.SHA256.HashData("synthetic receipt"u8);
        file.InspectionEvidenceRef = "synthetic-inspection";
        await doc.SaveChangesAsync(Cancel);
        return await doc.DocumentVersions.Where(x => x.DocumentId == owner.DocumentId)
            .Select(x => x.VersionId).SingleAsync(Cancel);
    }

    private sealed class TestActionProof : IFreshMfaEvidence
    {
        public Task<bool> IsValidAsync(HttpContext request, string operationCode, CancellationToken cancellationToken) =>
            Task.FromResult(operationCode is "ClaimFinance.ReportExternalPayment" or "ClaimFinance.ApproveInitialAmount"
                or "ClaimDisposition.Record" or "Relationship.Approve" or "ClaimFinance.RecordVerifiedPayment");
    }

    private sealed class TestCurrentShare : ICurrentRecipientEvidence
    {
        public Task<bool> VerifyAsync(TenantContext actor, Guid caseId, Guid requestId, int decisionVersion,
            VerifiedShare share, DbTransaction transaction, CancellationToken token) =>
            Task.FromResult(decisionVersion == 1 && share.AmountRials is 25 or 40);
    }

    private sealed class TestAmountEvidence(Guid first, Guid second) : IAllocatedAmountEvidence
    {
        public Task<IReadOnlyList<VerifiedShare>?> ResolveAsync(InsurerContext actor, Guid referralId, int claimVersion,
            decimal amountRials, Guid documentId, Guid documentVersionId, DbTransaction transaction, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<VerifiedShare>?>(amountRials == 50
                ? [new(first, 40, Guid.NewGuid(), Guid.NewGuid()), new(second, 10, Guid.NewGuid(), Guid.NewGuid())]
                : [new(first, amountRials, Guid.NewGuid(), Guid.NewGuid())]);

        public Task<bool> IsVerifiedAsync(InsurerContext actor, Guid referralId, int claimVersionNumber, decimal amountRials,
            Guid evidenceDocumentId, Guid evidenceVersionId, DbTransaction transaction, CancellationToken cancellationToken) =>
            Task.FromResult(amountRials is 0 or 25 or 50 && claimVersionNumber == 1);
    }

    private sealed class TestVerifiedReceiptEvidence : IVerifiedExternalPaymentEvidence
    {
        public Task<byte[]?> VerifyAsync(TenantContext actor, ExternalPaymentEvidenceScope scope, DbTransaction transaction,
            CancellationToken cancellationToken) =>
            Task.FromResult<byte[]?>(scope.AmountRials == 40m && scope.ClaimVersionNumber == 1
                ? System.Security.Cryptography.SHA256.HashData(scope.ReceiptVersionId.ToByteArray()) : null);
    }

    private sealed class TestDispositionEvidence : IClaimDispositionEvidence
    {
        public Task<bool> IsVerifiedAsync(TenantContext actor, Guid caseId, Guid requestId, int versionNumber, string outcome,
            Guid evidenceDocumentId, Guid evidenceVersionId, DbTransaction transaction, CancellationToken cancellationToken) =>
            Task.FromResult(outcome is "ZeroApproved" or "Cancelled" && versionNumber == 1);
    }

    private sealed class TestRelationshipEvidence(Guid onlyRelationshipId) : IRelationshipApprovalEvidence
    {
        public Task<bool> IsVerifiedAsync(Guid accountId, Guid membershipId, Guid organizationId, Guid relationshipId, Guid proposalVersionId,
            DbTransaction transaction, CancellationToken cancellationToken) => Task.FromResult(relationshipId == onlyRelationshipId);
    }

    private static async Task<Guid> SeedReferralAsync(string connectionString, TwoTenants data, Guid insurerId,
        Guid membershipId, Guid requestId)
    {
        var relation = await SeedInsurerAsync(connectionString, data, insurerId, membershipId);
        await data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET State = 'Open', LossKind = 'Financial' WHERE CaseId = @id", data.A.CaseId);
        return await SeedClaimAsync(connectionString, data.A, insurerId, relation, requestId);
    }

    internal static async Task<OrganizationRelationship> SeedInsurerAsync(string connectionString, TwoTenants data,
        Guid insurerId, Guid membershipId, Guid? insurerAccount = null)
    {
        var owner = data.A.Broker;
        var relation = new OrganizationRelationship
        {
            OrganizationRelationshipId = Guid.NewGuid(), BrokerageOrganizationId = owner.OrganizationId,
            InsurerOrganizationId = insurerId, ProposalVersionId = Guid.NewGuid(), RelationshipState = "Active", EffectiveFrom = Now,
        };
        RelationshipApproval Approval(string side, Guid organization, Guid membership) => new()
        {
            RelationshipApprovalId = Guid.NewGuid(), RelationshipId = relation.OrganizationRelationshipId,
            BrokerageOrganizationId = owner.OrganizationId, InsurerOrganizationId = insurerId,
            ProposalVersionId = relation.ProposalVersionId, ApprovalSide = side, ApproverOrganizationId = organization,
            ApproverMembershipId = membership, ApprovalOutcome = "Approved", DecidedAt = Now,
        };
        await using (OrgDbContext org = OrgDbContext.Create(connectionString))
        {
            org.AddRange(new Organization
            {
                OrganizationId = insurerId, OrganizationType = "InsuranceCompany", DisplayName = "Synthetic insurer",
                AccessState = "Active", StateEffectiveAt = Now,
            }, new Membership
            {
                MembershipId = membershipId, OrganizationId = insurerId, AccountId = insurerAccount ?? data.B.Broker.AccountId,
                MembershipState = "Active", EffectiveFrom = Now,
            }, relation, Approval("Brokerage", owner.OrganizationId, owner.MembershipId), Approval("Insurer", insurerId, membershipId));
            await org.SaveChangesAsync(Cancel);
        }

        return relation;
    }

    [Theory]
    [InlineData("Accepted")]
    [InlineData("Rejected")]
    public async Task InsurerIntake_RequiresMatchingRelationshipAndASeparateDecision(string outcome)
    {
        var connection = schema.RequireConnectionString();
        await using var data = await TwoTenants.SeedAsync(connection);
        var insurer = Guid.NewGuid();
        var membership = Guid.NewGuid();
        var owner = data.A.Broker;
        var link = await SeedInsurerAsync(connection, data, insurer, membership);
        (int Decisions, int Intakes, int Cases, int Insurers) removed;
        try
        {
            var other = data.B.Broker;
            await data.GrantRoleAsync(new Broker(other.AccountId, insurer, Guid.Empty, membership),
                RoleTypes.InsuranceClaimsOperator, TenantOperations.SubmitInsurerIntake);
            await data.GrantRoleAsync(owner, RoleTypes.Broker, TenantOperations.DecideIntake);
            await data.GrantRoleAsync(other, RoleTypes.Broker, TenantOperations.DecideIntake);
            await using var host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connection));
            using var carrier = await host.SignedInAsync(other.AccountId, membership, insurer);
            using var broker = await host.SignedInAsync(owner.AccountId, owner.MembershipId, owner.OrganizationId);
            using var unrelated = await host.SignedInAsync(other.AccountId, other.MembershipId, other.OrganizationId);
            var input = new
            {
                relationshipId = link.OrganizationRelationshipId, proposalVersionId = link.ProposalVersionId,
                facts = new { accidentKind = "SingleVehicle", lossKind = "Financial", accidentOccurredAt = host.Clock.GetUtcNow(),
                    manualAddress = "Test", registrantMobile = "09000000000", vehicles = new[] { new { vehicleModel = "Test" } } },
            };
            const string path = "/api/insurer/intakes";
            using var options = await carrier.GetAsync($"{path}/options?relationshipId={input.relationshipId}&proposalVersionId={input.proposalVersionId}", Cancel);
            Assert.Equal(HttpStatusCode.OK, options.StatusCode);
            var choices = await ReadBodyAsync(options);
            Assert.Contains(choices.GetProperty("accidentKinds").EnumerateArray(), v => v.GetString() == "SingleVehicle");
            Assert.Contains(choices.GetProperty("lossKinds").EnumerateArray(), v => v.GetString() == "Financial");
            using var retired = await carrier.GetAsync($"{path}/options?relationshipId={input.relationshipId}&proposalVersionId={Guid.NewGuid()}", Cancel);
            Assert.Equal(HttpStatusCode.NotFound, retired.StatusCode);
            using var invalid = await carrier.PostWithKeyAsync(path, input with { proposalVersionId = Guid.NewGuid() }, "test-handoff");
            Assert.Equal(HttpStatusCode.NotFound, invalid.StatusCode);
            using var sent = await carrier.PostWithKeyAsync(path, input, "test-handoff");
            Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
            var id = (await ReadBodyAsync(sent)).GetProperty("intakeId").GetGuid();
            using var replay = await carrier.PostWithKeyAsync(path, input, "test-handoff");
            Assert.Equal(id, (await ReadBodyAsync(replay)).GetProperty("intakeId").GetGuid());
            Assert.Equal(1, await data.CaseCountAsync(data.A));
            using var foreign = await unrelated.GetAsync("/api/intakes", Cancel);
            Assert.Equal(HttpStatusCode.OK, foreign.StatusCode);
            Assert.Empty((await ReadBodyAsync(foreign)).GetProperty("items").EnumerateArray());
            using var inbox = await broker.GetAsync("/api/intakes", Cancel);
            var pending = Assert.Single((await ReadBodyAsync(inbox)).GetProperty("items").EnumerateArray());
            Assert.Equal(id, pending.GetProperty("intakeId").GetGuid());
            Assert.Equal("Pending", pending.GetProperty("state").GetString());
            Assert.Equal("Synthetic insurer", pending.GetProperty("insurerName").GetString());
            using var filtered = await broker.GetAsync($"/api/intakes?state=Pending&id={id}&limit=1", Cancel);
            var first = await ReadBodyAsync(filtered);
            Assert.Equal(id, Assert.Single(first.GetProperty("items").EnumerateArray()).GetProperty("intakeId").GetGuid());
            Assert.Equal(System.Text.Json.JsonValueKind.Null, first.GetProperty("nextOffset").ValueKind);
            using var later = await broker.GetAsync($"/api/intakes?state=Pending&id={id}&offset=1&limit=1", Cancel);
            Assert.Empty((await ReadBodyAsync(later)).GetProperty("items").EnumerateArray());
            using var wrongState = await broker.GetAsync($"/api/intakes?state=Rejected&id={id}", Cancel);
            Assert.Empty((await ReadBodyAsync(wrongState)).GetProperty("items").EnumerateArray());
            // The number alone, for the brokerage that must decide, and no record that anybody read an intake.
            int reads = await QueueReadsAsync();
            Assert.Equal(1, await WaitingAsync(broker));
            Assert.Equal(0, await WaitingAsync(unrelated));
            using (var refused = await carrier.GetAsync("/api/intakes/summary", Cancel))
                Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal(reads, await QueueReadsAsync());
            var tag = "\"" + pending.GetProperty("version").GetString() + "\"";
            string decision = $"/api/intakes/{id}/decision";
            using var flagged = await broker.PostWithHeaderIfMatchAsync(decision,
                new { outcome = "DestinationReview", reason = "Test routing" }, tag);
            Assert.Equal(HttpStatusCode.OK, flagged.StatusCode);
            Assert.Equal(1, await WaitingAsync(broker));
            var body = new { outcome, reason = "Test decision" };
            using var stale = await broker.PostWithHeaderIfMatchAsync(decision, body, tag);
            Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
            using var receipt = await broker.PostWithHeaderIfMatchAsync(decision, body, flagged.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, receipt.StatusCode);
            var result = await ReadBodyAsync(receipt);
            Assert.Equal(id, result.GetProperty("intakeId").GetGuid());
            Assert.Equal(outcome, result.GetProperty("state").GetString());
            Assert.Equal(0, await WaitingAsync(broker));
            Assert.Equal(outcome == "Accepted" ? 2 : 1, await data.CaseCountAsync(data.A));
            Assert.Equal(1, await data.CaseCountAsync(data.B));
            using var status = await carrier.GetAsync(path, Cancel);
            var row = Assert.Single((await ReadBodyAsync(status)).GetProperty("items").EnumerateArray());
            Assert.Equal(id, row.GetProperty("intakeId").GetGuid());
            Assert.Equal(link.OrganizationRelationshipId, row.GetProperty("relationshipId").GetGuid());
            Assert.Equal(outcome, row.GetProperty("state").GetString());
            var timeline = row.GetProperty("decisions").EnumerateArray().ToArray();
            Assert.Equal(["DestinationReview", outcome], timeline.Select(x => x.GetProperty("outcome").GetString()));
            Assert.All(timeline, x => Assert.False(x.TryGetProperty("reason", out _)));
            Assert.Equal(timeline.Last().GetProperty("recordedAt").GetDateTimeOffset(), row.GetProperty("decidedAt").GetDateTimeOffset());

            await using var cases = CaseDbContext.Create(connection, TestTenant.For(owner.TenantId));
            var stored = await cases.Intakes.SingleAsync(x => x.IntakeId == id, Cancel);
            Assert.Equal(insurer, stored.InsurerOrganizationId);
            Assert.Equal(other.AccountId, stored.SenderAccountId);
            Assert.Equal(link.OrganizationRelationshipId, stored.RelationshipId);
            Assert.Equal(link.ProposalVersionId, stored.ProposalVersionId);
            Assert.Equal(outcome, stored.State);
            var decisions = await cases.IntakeDecisions.Where(x => x.IntakeId == id).OrderBy(x => x.Sequence).ToListAsync(Cancel);
            Assert.Equal(["DestinationReview", outcome], decisions.Select(x => x.Outcome));
            Assert.All(decisions, x => Assert.Equal(owner.AccountId, x.ActorAccountId));
            var audit = (await data.AuditAsync(data.A)).Where(x => x.ResourceId == id && x.OwnerTenantId == owner.TenantId);
            Assert.Contains(await data.AuditAsync(data.B), x => x.ResourceId == id && x.OwnerTenantId == owner.TenantId
                && x.ActingOrganizationId == insurer && x.ActionCode == "Intake.Submit");
            Assert.Contains(audit, x => x.ActionCode == "Intake.DestinationReview");
            Assert.Contains(audit, x => x.ActionCode == "Intake." + outcome);
            if (outcome == "Accepted")
            {
                var caseId = result.GetProperty("registeredCaseId").GetGuid();
                Assert.Equal(caseId, stored.RegisteredCaseId);
                Assert.Equal(caseId, row.GetProperty("registeredCaseId").GetGuid());
                var registered = await cases.CaseRecords.SingleAsync(x => x.CaseId == caseId, Cancel);
                Assert.Equal(insurer, registered.RegisteringOrganizationId);
                Assert.Equal("CaseRegistered", Assert.Single(await data.HistoryAsync(caseId)).ChangeKind);
            }
            else
            {
                Assert.Null(stored.RegisteredCaseId);
                Assert.Equal(System.Text.Json.JsonValueKind.Null, result.GetProperty("registeredCaseId").ValueKind);
                Assert.Equal(System.Text.Json.JsonValueKind.Null, row.GetProperty("registeredCaseId").ValueKind);
            }
        }
        finally
        {
            removed = await RemoveIntakeFixtureAsync(connection, owner.TenantId, link, membership);
        }

        async Task<int> WaitingAsync(HttpClient client)
        {
            using var summary = await client.GetAsync("/api/intakes/summary", Cancel);
            Assert.Equal(HttpStatusCode.OK, summary.StatusCode);
            Assert.True(summary.Headers.CacheControl?.NoStore);
            var only = Assert.Single((await ReadBodyAsync(summary)).EnumerateObject());
            Assert.Equal("waiting", only.Name);
            return only.Value.GetInt32();
        }

        async Task<int> QueueReadsAsync() => (await data.AuditAsync(data.A)).Count(x => x.ActionCode == "Intake.ReadQueue");

        // Verify each business effect independently of the number of supporting IAM/Org records.
        Assert.Equal(2, removed.Decisions);
        Assert.Equal(1, removed.Intakes);
        Assert.Equal(outcome == "Accepted" ? 1 : 0, removed.Cases);
        Assert.Equal(1, removed.Insurers);
    }

    private static async Task<(int Decisions, int Intakes, int Cases, int Insurers)> RemoveIntakeFixtureAsync(
        string connectionString, Guid tenant, OrganizationRelationship link, Guid membership)
    {
        await using var connection = new Microsoft.Data.SqlClient.SqlConnection(connectionString);
        await connection.OpenAsync(CancellationToken.None);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @decisions int, @intakes int, @cases int, @insurers int;
            DELETE d FROM dbo.Case_IntakeDecision d JOIN dbo.Case_Intake i
                ON d.OwnerTenantId = i.OwnerTenantId AND d.IntakeId = i.IntakeId
                WHERE i.OwnerTenantId = @tenant AND i.InsurerOrganizationId = @insurer AND i.RelationshipId = @relationship;
            SET @decisions = @@ROWCOUNT;
            DELETE dbo.Case_Intake
                WHERE OwnerTenantId = @tenant AND InsurerOrganizationId = @insurer AND RelationshipId = @relationship;
            SET @intakes = @@ROWCOUNT;
            DELETE h FROM dbo.Case_CaseHistory h JOIN dbo.Case_CaseRecord c
                ON h.OwnerTenantId = c.OwnerTenantId AND h.CaseId = c.CaseId
                WHERE c.OwnerTenantId = @tenant AND c.RegisteringOrganizationId = @insurer;
            DELETE v FROM dbo.Case_CaseVehicle v JOIN dbo.Case_CaseRecord c
                ON v.OwnerTenantId = c.OwnerTenantId AND v.CaseId = c.CaseId
                WHERE c.OwnerTenantId = @tenant AND c.RegisteringOrganizationId = @insurer;
            DELETE dbo.Case_CaseRecord WHERE OwnerTenantId = @tenant AND RegisteringOrganizationId = @insurer;
            SET @cases = @@ROWCOUNT;
            DELETE dbo.Iam_ReferenceSession WHERE ActingOrganizationId = @insurer AND MembershipId = @membership;
            DELETE dbo.Org_RelationshipApproval WHERE InsurerOrganizationId = @insurer AND RelationshipId = @relationship;
            DELETE dbo.Org_OrganizationRelationship WHERE InsurerOrganizationId = @insurer AND OrganizationRelationshipId = @relationship;
            DELETE dbo.Org_MembershipRoleGrant WHERE OrganizationId = @insurer AND MembershipId = @membership;
            DELETE dbo.Org_RolePermission WHERE OrganizationId = @insurer;
            DELETE dbo.Org_OrganizationRole WHERE OrganizationId = @insurer;
            DELETE dbo.Org_Permission WHERE OrganizationId = @insurer;
            DELETE dbo.Org_Membership WHERE OrganizationId = @insurer AND MembershipId = @membership;
            DELETE dbo.Org_Organization WHERE OrganizationId = @insurer;
            SET @insurers = @@ROWCOUNT;
            COMMIT TRANSACTION;
            SELECT @decisions, @intakes, @cases, @insurers;
            """;
        command.Parameters.AddWithValue("@tenant", tenant);
        command.Parameters.AddWithValue("@insurer", link.InsurerOrganizationId);
        command.Parameters.AddWithValue("@relationship", link.OrganizationRelationshipId);
        command.Parameters.AddWithValue("@membership", membership);
        await using var reader = await command.ExecuteReaderAsync(CancellationToken.None);
        Assert.True(await reader.ReadAsync(CancellationToken.None));
        return (reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3));
    }

    private static async Task<OrganizationRelationship> FindRelationshipAsync(string connectionString, Guid insurerId)
    {
        await using OrgDbContext org = OrgDbContext.Create(connectionString);
        return await org.OrganizationRelationships.SingleAsync(x => x.InsurerOrganizationId == insurerId, Cancel);
    }

    internal static async Task<Guid> SeedClaimAsync(string connectionString, SeededTenant tenantCase, Guid insurerId,
        OrganizationRelationship relation, Guid requestId, Guid? recipientPartyId = null)
    {
        var owner = tenantCase.Broker;
        Guid caseId = tenantCase.CaseId;
        TestTenant tenant = TestTenant.For(owner.TenantId);
        await using DocDbContext doc = DocDbContext.Create(connectionString, tenant);
        Guid docVersion = await doc.DocumentVersions.Where(x => x.DocumentId == tenantCase.DocumentId)
            .Select(x => x.VersionId).SingleAsync(Cancel);
        await using ClmDbContext clm = ClmDbContext.Create(connectionString, tenant);
        Guid referralId = Guid.NewGuid();
        clm.AddRange(new ClaimRequest
        {
            OwnerTenantId = owner.TenantId, CaseId = caseId, RequestId = requestId,
            State = "Submitted", CreatedAt = Now, UpdatedAt = Now,
        }, new ClaimVersion
        {
            OwnerTenantId = owner.TenantId, CaseId = caseId, RequestId = requestId, VersionNumber = 1,
            ClaimKind = "Financial", InsurerOrganizationId = insurerId, RecipientPartyId = recipientPartyId,
        }, new ClaimReferral
        {
            OwnerTenantId = owner.TenantId, CaseId = caseId, RequestId = requestId, ReferralId = referralId,
            ClaimVersionNumber = 1, InsurerOrganizationId = insurerId, RelationshipId = relation.OrganizationRelationshipId,
            RelationshipProposalVersionId = relation.ProposalVersionId, CoverageEvidenceDocumentId = tenantCase.DocumentId,
            CoverageEvidenceVersionId = docVersion, SubmittedAt = Now,
        });
        await clm.SaveChangesAsync(Cancel);
        return referralId;
    }
}
