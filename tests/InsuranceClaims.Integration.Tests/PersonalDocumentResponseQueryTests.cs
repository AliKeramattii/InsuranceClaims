using InsuranceClaims.Modules.Doc.Api;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class PersonalDocumentResponseQueryTests
{
    [Fact]
    public void LatestResponseQueries_KeepCaseRequestTenantAndAccountInSql()
    {
        var options = new DbContextOptionsBuilder<DocDbContext>()
            .UseSqlServer("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True").Options;
        var scope = new PersonalSessionScope(Guid.NewGuid(), Guid.NewGuid());
        using DocDbContext documents = new(options, scope);
        Guid caseId = Guid.NewGuid();
        Guid requestId = Guid.NewGuid();
        Guid itemId = Guid.NewGuid();
        var responses = DocumentRequestEndpoints.SubmissionViews(documents, caseId, requestId);
        string sql = responses.Where(response => response.AccountId == scope.AccountId
            && response.Submission.ItemId == itemId).ToQueryString();
        foreach (Guid id in new[] { scope.TenantId, scope.AccountId, caseId, requestId, itemId })
        {
            Assert.Contains(id.ToString(), sql, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Contains("NOT EXISTS", sql, StringComparison.Ordinal);
        Assert.Contains("[InspectionEvidenceRef]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[StorageRef]", sql, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Quarantined", "rejected-scan", "Accepted", "Quarantined")]
    [InlineData("Available", null, "Accepted", "Quarantined")]
    [InlineData("Available", "synthetic-scan", null, "Submitted")]
    [InlineData("Available", "synthetic-scan", "CorrectionRequired", "CorrectionRequired")]
    [InlineData("Available", "synthetic-scan", "Accepted", "Accepted")]
    public void AScanAloneDoesNotAcceptAResponse(string fileState, string? evidence, string? review, string expected) =>
        Assert.Equal(expected, DocumentRequestEndpoints.SubmissionView.StateOf(fileState, evidence, review));
}
