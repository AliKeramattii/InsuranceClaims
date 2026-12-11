using Microsoft.Data.SqlClient;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Proves on the real engine that the environment satisfies the Phase 06 prerequisites.
/// Skipped when IC_TEST_SQL is not set; scripts/Test-SqlIntegration.ps1 sets it.
/// </summary>
public sealed class SqlEnvironmentTests
{
    [Fact]
    public async Task Connection_ReachesTheTestCatalogAtCompatibilityLevel150()
    {
        Assert.Equal(SqlTestTarget.Catalog, await ScalarAsync("SELECT DB_NAME();"));
        Assert.Equal((byte)150, await ScalarAsync(
            "SELECT compatibility_level FROM sys.databases WHERE name = DB_NAME();"));
    }

    [Fact]
    public async Task Login_IsTheRestrictedDeveloperAccount()
    {
        string login = Assert.IsType<string>(await ScalarAsync("SELECT ORIGINAL_LOGIN();"));

        Assert.EndsWith(@"\IC_Developer", login, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("sysadmin")]
    [InlineData("serveradmin")]
    [InlineData("securityadmin")]
    [InlineData("dbcreator")]
    public async Task Login_HasNoPrivilegedServerRole(string role)
    {
        Assert.Equal(0, await ScalarAsync(
            "SELECT IS_SRVROLEMEMBER(@value);", role));
    }

    [Theory]
    [InlineData("CREATE TABLE")]
    [InlineData("CONNECT")]
    public async Task Login_HasTheDatabasePermission(string permission)
    {
        Assert.Equal(1, await ScalarAsync(
            "SELECT HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', @value);", permission));
    }

    [Theory]
    [InlineData("ALTER")]
    [InlineData("SELECT")]
    [InlineData("INSERT")]
    [InlineData("UPDATE")]
    [InlineData("DELETE")]
    [InlineData("REFERENCES")]
    public async Task Login_HasTheDboSchemaPermission(string permission)
    {
        Assert.Equal(1, await ScalarAsync(
            "SELECT HAS_PERMS_BY_NAME('dbo', 'SCHEMA', @value);", permission));
    }

    private static async Task<object?> ScalarAsync(string sql, string? value = null)
    {
        string? configured = Environment.GetEnvironmentVariable(SqlTestTarget.EnvironmentVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(configured),
            $"{SqlTestTarget.EnvironmentVariable} is not set. Run scripts/Test-SqlIntegration.ps1 as IC_Developer.");

        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using SqlConnection connection = new(SqlTestTarget.Validate(configured!));
        await connection.OpenAsync(cancellationToken);
        await using SqlCommand command = new(sql, connection);
        if (value is not null)
        {
            command.Parameters.AddWithValue("@value", value);
        }

        return await command.ExecuteScalarAsync(cancellationToken);
    }
}
