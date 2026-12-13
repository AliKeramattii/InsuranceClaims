using System.Buffers.Text;
using System.Data;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Modules.Org.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Org.Api;

internal static partial class RelationshipEndpoints
{
    internal static Task<IResult> ApproveForBrokerageAsync(Guid relationshipId, HttpContext http, ICurrentTenant tenant,
        OrgDbContext database, MembershipAuthorityReader permissions, IAuditTrail audit, TimeProvider clock, CancellationToken token)
    {
        TenantContext actor = tenant.Context!;
        return ApproveAsync(relationshipId, new(actor.AccountId, actor.MembershipId, actor.OrganizationId, actor.TenantId),
            http, database, permissions, audit, clock, token);
    }

    internal static Task<IResult> ApproveForInsurerAsync(Guid relationshipId, HttpContext http, ICurrentInsurer currentInsurer,
        OrgDbContext database, MembershipAuthorityReader permissions, IAuditTrail audit, TimeProvider clock, CancellationToken token)
    {
        InsurerContext actor = currentInsurer.Context!;
        return ApproveAsync(relationshipId, new(actor.AccountId, actor.MembershipId, actor.OrganizationId, null),
            http, database, permissions, audit, clock, token);
    }

    private static async Task<IResult> ApproveAsync(Guid relationshipId, RelationshipActor actor, HttpContext http,
        OrgDbContext database, MembershipAuthorityReader permissions, IAuditTrail audit, TimeProvider clock, CancellationToken token)
    {
        bool isBrokerage = actor.TenantId.HasValue;
        var scoped = database.OrganizationRelationships.Where(x => x.OrganizationRelationshipId == relationshipId
            && (isBrokerage ? x.BrokerageOrganizationId : x.InsurerOrganizationId) == actor.OrganizationId);
        Guid? brokerageId = await scoped.Select(x => (Guid?)x.BrokerageOrganizationId).SingleOrDefaultAsync(token);
        if (brokerageId is null)
        {
            return new ApiProblem(StatusCodes.Status404NotFound, "resource_unavailable");
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        _ = await database.Organizations.FromSql($"""
            SELECT * FROM dbo.Org_Organization WITH (UPDLOCK)
            WHERE OrganizationId = {brokerageId.Value}
            """).Select(x => x.OrganizationId).SingleAsync(token);

        OrganizationRelationship? relationship = await scoped.SingleOrDefaultAsync(token);
        if (relationship is null)
        {
            return new ApiProblem(StatusCodes.Status404NotFound, "resource_unavailable");
        }
        if (http.Request.Headers.IfMatch.Count == 0)
        {
            return new ApiProblem(StatusCodes.Status428PreconditionRequired);
        }
        if (http.Request.Headers.IfMatch is not [{ } version] || version != $"\"{VersionOf(relationship.RowVersion)}\"")
        {
            return new ApiProblem(StatusCodes.Status412PreconditionFailed);
        }

        DateTimeOffset now = clock.GetUtcNow();
        if (relationship.RelationshipState != "Pending" || relationship.EffectiveUntil <= now)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "relationship_proposal_not_pending");
        }

        TenantOperation operation = TenantOperations.ApproveRelationships;
        MembershipAuthority authority = await permissions.ReadAsync(actor.MembershipId, token);
        bool allowed = isBrokerage ? authority.Allows(operation) : authority.AllowsAsInsurer(operation);
        if (!allowed || !await database.Memberships.AnyAsync(membership => membership.AccountId == actor.AccountId
            && membership.MembershipId == actor.MembershipId && membership.OrganizationId == actor.OrganizationId
            && membership.MembershipState == "Active" && membership.EffectiveFrom <= now
            && (membership.EffectiveUntil == null || membership.EffectiveUntil > now), token))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "permission_denied");
        }
        if (await database.Organizations.CountAsync(x => x.AccessState == "Active"
            && (x.OrganizationId == relationship.BrokerageOrganizationId || x.OrganizationId == relationship.InsurerOrganizationId), token) != 2)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "relationship_organization_unavailable");
        }

        string side = isBrokerage ? "Brokerage" : "Insurer";
        var approvals = await database.RelationshipApprovals.Where(x => x.RelationshipId == relationshipId
            && x.ProposalVersionId == relationship.ProposalVersionId).ToListAsync(token);
        if (approvals.Any(x => x.ApprovalSide == side || x.ApprovalOutcome != "Approved" || x.DecidedAt > now))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "relationship_approval_unavailable");
        }
        bool activate = approvals.Count == 1;
        if (activate && await database.OrganizationRelationships.AnyAsync(x => x.OrganizationRelationshipId != relationshipId
            && x.BrokerageOrganizationId == relationship.BrokerageOrganizationId && x.InsurerOrganizationId == relationship.InsurerOrganizationId
            && x.RelationshipState == "Active", token))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "relationship_pair_already_active");
        }

        if (http.RequestServices.GetService<IFreshMfaEvidence>() is not { } mfa
            || !await mfa.IsValidAsync(http, operation.Code, token))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }
        var shared = transaction.GetDbTransaction();
        if (http.RequestServices.GetService<IRelationshipApprovalEvidence>() is not { } evidence
            || !await evidence.IsVerifiedAsync(actor.AccountId, actor.MembershipId, actor.OrganizationId, relationshipId,
                relationship.ProposalVersionId, shared, token))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "relationship_approval_evidence_unavailable");
        }

        database.RelationshipApprovals.Add(new RelationshipApproval
        {
            RelationshipApprovalId = Guid.NewGuid(), RelationshipId = relationshipId, ProposalVersionId = relationship.ProposalVersionId,
            BrokerageOrganizationId = relationship.BrokerageOrganizationId, InsurerOrganizationId = relationship.InsurerOrganizationId,
            ApproverOrganizationId = actor.OrganizationId, ApproverMembershipId = actor.MembershipId, ApprovalSide = side,
            ApprovalOutcome = "Approved", DecidedAt = now,
        });
        if (activate)
        {
            relationship.RelationshipState = "Active";
            relationship.EffectiveFrom = relationship.EffectiveFrom > now ? relationship.EffectiveFrom : now;
        }
        database.Entry(relationship).Property(x => x.RelationshipState).IsModified = true;
        try
        {
            await database.SaveChangesAsync(token);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ApiProblem(StatusCodes.Status412PreconditionFailed);
        }

        string savedVersion = VersionOf(relationship.RowVersion);
        await audit.AppendAsync(shared, new AuditEffect(operation.Code, actor.AccountId, actor.TenantId,
            actor.OrganizationId, "OrganizationRelationship", relationshipId)
        {
            ResourceVersion = savedVersion,
            OutcomeCode = side,
        }, token);
        await transaction.CommitAsync(token);
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.ETag = $"\"{savedVersion}\"";
        return Results.Ok(new { relationshipId, relationship.ProposalVersionId, recordedState = relationship.RelationshipState, approvalSide = side });
    }

    private static string VersionOf(byte[] rowVersion) => Base64Url.EncodeToString(rowVersion);

    private sealed record RelationshipActor(Guid AccountId, Guid MembershipId, Guid OrganizationId, Guid? TenantId);
}
