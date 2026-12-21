using System.Data;
using System.Globalization;
using System.Numerics;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class ClaimDraftEndpoints
{
    private static async Task<IResult> GetCaseFinancialSummaryAsync(Guid caseId, HttpContext http,
        ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken token)
    {
        ClaimFinancialSummary summary;
        await using (var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token))
        {
            if (await cases.LockAsync(caseId, transaction.GetDbTransaction(), token) is null) return Unavailable();
            var requests = await database.Requests.AsNoTracking().Where(x => x.CaseId == caseId)
                .Select(x => x.RequestId).ToListAsync(token);
            var approvals = await database.CurrentAmountDecisions(caseId).AsNoTracking()
                .ToDictionaryAsync(x => x.RequestId, x => x.AmountRials, token);
            var payments = await database.CurrentPaymentVersions(caseId).Where(x => x.State == "Valid")
                .GroupBy(x => x.RequestId).Select(g => new { Id = g.Key, Paid = g.Sum(x => x.AmountRials) })
                .ToDictionaryAsync(x => x.Id, x => x.Paid, token);
            summary = ClaimFinancialSummary.Aggregate(requests.Select(id =>
                (approvals.TryGetValue(id, out decimal amount) ? (decimal?)amount : null, payments.GetValueOrDefault(id))));
            await transaction.CommitAsync(token);
        }
        var actor = Tenant(tenant);
        await audit.RecordDisclosureAsync(new AuditEffect(TenantOperations.ReadClaimFinancials.Code,
            actor.AccountId, actor.TenantId, actor.OrganizationId, "Case", caseId) { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(summary);
    }

    private static async Task<IResult> GetFinancialSummaryAsync(Guid caseId, Guid requestId, HttpContext http,
        ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant, IDisclosureAudit audit,
        CancellationToken cancellationToken)
    {
        ClaimFinancialSummary summary;
        await using (var transaction = await database.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken))
        {
            CaseStatus? parent = await cases.LockAsync(caseId, transaction.GetDbTransaction(), cancellationToken);
            var claim = await database.Requests.AsNoTracking().SingleOrDefaultAsync(
                x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
            if (parent is null || claim is null)
            {
                return Unavailable();
            }

            ClaimSettlementFacts facts = await ReadSettlementFactsAsync(database, claim, parent.State == "Open", cancellationToken);
            ClaimSettlementReadiness readiness = ClaimSettlementReadiness.Evaluate(facts);
            if (readiness.ProposedOutcome is not null && http.RequestServices.GetService<IClaimDispositionEvidence>() is null)
            {
                readiness = readiness with { Blockers = [.. readiness.Blockers, "claim_disposition_evidence_unavailable"] };
            }
            IReadOnlyList<string> cancellation = await CancellationBlockersAsync(database, claim, facts, cancellationToken);
            if (http.RequestServices.GetService<IClaimDispositionEvidence>() is null)
            {
                cancellation = [.. cancellation, "claim_disposition_evidence_unavailable"];
            }
            var shares = facts.Approval == null ? [] : await database.Allocations.AsNoTracking()
                .Where(x => x.CaseId == caseId && x.RequestId == requestId && x.DecisionVersion == facts.Approval.VersionNumber)
                .OrderBy(x => x.PartyId).Select(x => new
                {
                    x.PartyId, x.AmountRials,
                    Paid = database.PaymentVersions.Where(p => p.CaseId == caseId && p.RequestId == requestId
                        && p.State == "Valid" && p.RecipientPartyId == x.PartyId && p.AmountDecisionVersionNumber == x.DecisionVersion
                        && !database.PaymentVersions.Any(v => v.CaseId == caseId && v.RequestId == requestId
                            && v.PaymentId == p.PaymentId && v.VersionNumber > p.VersionNumber)).Sum(p => p.AmountRials),
                }).ToListAsync(cancellationToken);
            summary = ClaimFinancialSummary.FromTotals(facts.Approval?.AmountRials, facts.Paid) with
            {
                Settlement = readiness,
                CancellationBlockers = cancellation,
                Allocations = shares.Select(x => new RecipientBalance(x.PartyId, ClaimFinancialSummary.Rials(x.AmountRials),
                    ClaimFinancialSummary.Rials(x.Paid), ClaimFinancialSummary.Rials(x.AmountRials - x.Paid))).ToArray(),
            };
            SetETag(http, VersionOf(claim));
            await transaction.CommitAsync(cancellationToken);
        }

        await AuditFinancialReadAsync(audit, Tenant(tenant), requestId, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(summary);
    }

    private static async Task<ClaimSettlementFacts> ReadSettlementFactsAsync(ClmDbContext database,
        ClaimRequest claim, bool caseOpen, CancellationToken cancellationToken)
    {
        Guid caseId = claim.CaseId;
        Guid requestId = claim.RequestId;
        var current = await CurrentVersionAsync(database, caseId, requestId, cancellationToken);
        var approval = await database.CurrentAmountDecisions(caseId).AsNoTracking()
            .SingleOrDefaultAsync(x => x.RequestId == requestId, cancellationToken);
        decimal paid = await CurrentPaymentVersions(database, caseId, requestId)
            .Where(x => x.State == "Valid").SumAsync(x => x.AmountRials, cancellationToken);
        bool disposed = await database.Dispositions.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId
            && x.ClaimVersionNumber == current.VersionNumber, cancellationToken);
        bool objection = await database.OpenObjections(caseId).AnyAsync(objection => database.Referrals.Any(referral =>
            referral.CaseId == caseId && referral.ReferralId == objection.ReferralId && referral.RequestId == requestId),
            cancellationToken);
        bool discrepancy = await database.OpenDiscrepancies(caseId).AnyAsync(x => x.RequestId == requestId, cancellationToken);
        bool basisNeedsReview = paid > 0 && approval is not null
            && (await database.PaymentsNeedingBasisReview(caseId).AnyAsync(x => x.RequestId == requestId, cancellationToken)
                || paid == approval.AmountRials && await database.UnsettledShares(caseId)
                    .AnyAsync(x => x.RequestId == requestId, cancellationToken));
        return new(claim.State, caseOpen, current.VersionNumber, approval, paid, disposed, objection, discrepancy, basisNeedsReview);
    }

    private static async Task<IResult> GetApprovedAmountHistoryAsync(Guid caseId, Guid requestId, int? beforeVersion,
        HttpContext http, ClmDbContext database, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken cancellationToken)
    {
        if (beforeVersion is <= 0)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["beforeVersion"] = ["Must be greater than zero."] });
        }
        if (!await database.Requests.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken))
        {
            return Unavailable();
        }

        var page = await database.AmountDecisions.AsNoTracking()
            .Where(x => x.CaseId == caseId && x.RequestId == requestId && (beforeVersion == null || x.VersionNumber < beforeVersion))
            .OrderByDescending(x => x.VersionNumber).Take(ListLimit + 1)
            .Select(x => new
            {
                x.VersionNumber, x.ClaimVersionNumber, x.AmountRials, x.ReferralId, x.ResponseSequence,
                x.EvidenceDocumentId, x.EvidenceVersionId, x.RecordedByAccountId, x.RecordedAt,
            }).ToListAsync(cancellationToken);
        TenantContext actor = Tenant(tenant);
        await audit.RecordDisclosureAsync(new AuditEffect("ClaimAmount.ReadHistory", actor.AccountId, actor.TenantId,
            actor.OrganizationId, ResourceKind, requestId) { AuditKind = "SensitiveAccess" }, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new
        {
            items = page.Take(ListLimit).Select(x => new
            {
                x.VersionNumber, x.ClaimVersionNumber, amountRials = ClaimFinancialSummary.Rials(x.AmountRials),
                x.ReferralId, x.ResponseSequence, x.EvidenceDocumentId, x.EvidenceVersionId, x.RecordedByAccountId, x.RecordedAt,
            }),
            nextBeforeVersion = page.Count > ListLimit ? (int?)page[ListLimit - 1].VersionNumber : null,
        });
    }

    private static IQueryable<ClaimPaymentVersion> CurrentPaymentVersions(ClmDbContext database, Guid caseId, Guid requestId) =>
        database.CurrentPaymentVersions(caseId).Where(version => version.RequestId == requestId);

    private static Task AuditFinancialReadAsync(IDisclosureAudit audit, TenantContext actor, Guid requestId,
        CancellationToken cancellationToken) =>
        audit.RecordDisclosureAsync(new AuditEffect(TenantOperations.ReadClaimFinancials.Code,
            actor.AccountId, actor.TenantId, actor.OrganizationId, ResourceKind, requestId)
        {
            AuditKind = "SensitiveAccess",
        }, cancellationToken);
}

internal sealed record RecipientBalance(Guid PartyId, string AmountRials, string PaidRials, string BalanceRials);
internal sealed record ClaimFinancialSummary(string? ApprovedAmountRials, string PaidAmountRials,
    string? BalanceRials, string? OutstandingRials, string? OverpaymentRials)
{
    public IReadOnlyList<RecipientBalance>? Allocations { get; init; }
    public ClaimSettlementReadiness? Settlement { get; init; }
    public IReadOnlyList<string>? CancellationBlockers { get; init; }

    internal static ClaimFinancialSummary Aggregate(IEnumerable<(decimal? Approved, decimal Paid)> rows)
    {
        BigInteger approved = 0, paid = 0, outstanding = 0, excess = 0;
        bool known = true;
        foreach (var row in rows)
        {
            paid += new BigInteger(row.Paid);
            if (row.Approved is not decimal amount) { known = false; continue; }
            approved += new BigInteger(amount);
            outstanding += new BigInteger(Math.Max(0, amount - row.Paid));
            excess += new BigInteger(Math.Max(0, row.Paid - amount));
        }
        string? IfKnown(BigInteger value) => known ? value.ToString(CultureInfo.InvariantCulture) : null;
        return new(IfKnown(approved), paid.ToString(CultureInfo.InvariantCulture), IfKnown(approved - paid),
            IfKnown(outstanding), IfKnown(excess));
    }

    internal static ClaimFinancialSummary FromTotals(decimal? approved, decimal paid)
    {
        if (approved is not { } amount)
        {
            return new(null, Rials(paid), null, null, null);
        }

        decimal balance = amount - paid;
        return new(Rials(amount), Rials(paid), Rials(balance), Rials(Math.Max(balance, 0)),
            Rials(Math.Max(-balance, 0)));
    }

    internal static string Rials(decimal amount) => amount.ToString("0", CultureInfo.InvariantCulture);
}

internal sealed record ClaimSettlementFacts(string ClaimState, bool CaseOpen, int ClaimVersionNumber,
    ClaimAmountDecision? Approval, decimal Paid, bool Disposed, bool OpenObjection, bool OpenDiscrepancy,
    bool PaymentBasisNeedsReview);

internal sealed record ClaimSettlementReadiness(int ClaimVersionNumber, int? ApprovedAmountVersion,
    string? ProposedOutcome, IReadOnlyList<string> Blockers)
{
    internal static ClaimSettlementReadiness Evaluate(ClaimSettlementFacts facts)
    {
        List<string> blockers = [];
        if (!facts.CaseOpen)
        {
            blockers.Add("case_not_open");
        }
        if (facts.Disposed)
        {
            blockers.Add("claim_already_disposed");
        }
        if (facts.OpenObjection)
        {
            blockers.Add("claim_objection_pending");
        }
        if (facts.OpenDiscrepancy)
        {
            blockers.Add("financial_discrepancy_open");
        }
        if (facts.PaymentBasisNeedsReview)
        {
            blockers.Add("payment_basis_review_required");
        }

        string? outcome = null;
        if (facts.ClaimState == "Accepted")
        {
            if (facts.Approval is not { } approval || approval.ClaimVersionNumber != facts.ClaimVersionNumber)
            {
                blockers.Add("approved_payment_basis_required");
            }
            else if (facts.Paid < approval.AmountRials)
            {
                blockers.Add("payment_outstanding");
            }
            else if (facts.Paid > approval.AmountRials)
            {
                blockers.Add("payment_excess");
            }
            else
            {
                outcome = approval.AmountRials == 0 ? "ZeroApproved" : "Settled";
            }
        }
        else if (facts.ClaimState == "FinalRejection" && facts.Approval is null && facts.Paid == 0)
        {
            outcome = "FinalRejectionResolved";
        }
        else
        {
            blockers.Add("claim_not_disposable");
        }

        return new(facts.ClaimVersionNumber, facts.Approval?.VersionNumber, blockers.Count == 0 ? outcome : null, blockers);
    }
}
