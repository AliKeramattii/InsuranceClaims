using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The guard that keeps integration tests away from any other database. Needs no server.</summary>
public sealed class SqlTestTargetTests
{
    private const string Valid =
        @"Data Source=lpc:localhost\SQLSERVER2019;Initial Catalog=InsuranceClaims_Test;Integrated Security=True;Encrypt=True;TrustServerCertificate=False";

    [Fact]
    public void Validate_AcceptsTheIsolatedTestCatalog()
    {
        Assert.Equal(Valid, SqlTestTarget.Validate(Valid));
    }

    [Theory]
    [InlineData("Initial Catalog=InsuranceClaims_Test", "Initial Catalog=InsuranceClaims_Dev")]
    [InlineData("Initial Catalog=InsuranceClaims_Test", "Initial Catalog=master")]
    [InlineData("Initial Catalog=InsuranceClaims_Test;", "")]
    [InlineData("Integrated Security=True", "Integrated Security=False")]
    [InlineData("Integrated Security=True", "Integrated Security=True;User ID=someone")]
    [InlineData("Encrypt=True", "Encrypt=False")]
    [InlineData("TrustServerCertificate=False", "TrustServerCertificate=True")]
    [InlineData("TrustServerCertificate=False", @"TrustServerCertificate=False;AttachDBFilename=C:\data\other.mdf")]
    public void Validate_RejectsAnyOtherTarget(string part, string replacement)
    {
        string connectionString = Valid.Replace(part, replacement, StringComparison.Ordinal);

        Assert.NotEqual(Valid, connectionString);
        Assert.Throws<InvalidOperationException>(() => SqlTestTarget.Validate(connectionString));
    }
}
