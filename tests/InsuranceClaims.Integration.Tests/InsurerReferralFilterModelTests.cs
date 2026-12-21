using InsuranceClaims.Modules.Clm.Api;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class InsurerReferralFilterModelTests
{
    [Fact]
    public void TheInsurerProjectionBindsTheRecipientAndTheEntireCurrentRelationship()
    {
        using ClmDbContext database = ClmDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        Guid insurer = Guid.NewGuid();
        InsurerRelationshipAccess proof = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        string sql = InsurerReferralEndpoints.QueueRows(database, insurer, [proof], "Accepted", Guid.NewGuid())
            .OrderByDescending(x => x.SubmittedAt).ThenBy(x => x.ReferralId).Skip(5).Take(6).ToQueryString();
        Assert.Contains("Accepted", sql);
        Assert.Contains("OFFSET", sql);
        Assert.Contains($"{proof.BrokerageTenantId:D}:{proof.RelationshipId:D}:{proof.ProposalVersionId:D}", sql);
        Assert.Contains(insurer.ToString(), sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("WHERE", sql);
        Assert.Contains("[InsurerOrganizationId]", sql);
        Assert.Contains("[OwnerTenantId]", sql);
        Assert.Contains("[RelationshipId]", sql);
        Assert.Contains("[RelationshipProposalVersionId]", sql);
        Assert.Contains("[ReferralId]", sql);
        Assert.Contains("[Outcome]", sql);
        Assert.Contains("ORDER BY", sql);
    }
}
