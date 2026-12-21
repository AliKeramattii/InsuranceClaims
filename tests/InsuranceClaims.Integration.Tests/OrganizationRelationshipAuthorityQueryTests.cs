using System.Text.RegularExpressions;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Modules.Org.Tenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class OrganizationRelationshipAuthorityQueryTests
{
    [Fact]
    public void LockedEvidenceTranslatesBothApprovalChecksWithHoldLocks()
    {
        using OrgDbContext database = OrgDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        OrganizationRelationshipAuthority authority = new(database, TimeProvider.System);

        string sql = authority.LockedEvidenceQuery(database, Guid.NewGuid(), Guid.NewGuid()).Take(2).ToQueryString();

        Assert.Equal(2, Regex.Matches(sql, @"\bEXISTS\s*\(").Count);
        Assert.Equal(2, Regex.Matches(sql, @"dbo\.Org_RelationshipApproval WITH \(HOLDLOCK\)").Count);
        Assert.Contains("[DisplayName]", sql);
        Assert.Contains("'Brokerage'", sql);
        Assert.Contains("'Insurer'", sql);
    }
}
