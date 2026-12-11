using Microsoft.Data.SqlClient;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The only database integration tests may touch: the isolated local test catalog, reached with
/// Windows authentication over a validated, encrypted connection (ADR-243).
/// </summary>
internal static class SqlTestTarget
{
    internal const string EnvironmentVariable = "IC_TEST_SQL";
    internal const string Catalog = "InsuranceClaims_Test";

    /// <summary>Returns the connection string if it is acceptable. Messages never echo the value.</summary>
    internal static string Validate(string connectionString)
    {
        SqlConnectionStringBuilder builder = new(connectionString);

        Require(string.Equals(builder.InitialCatalog, Catalog, StringComparison.OrdinalIgnoreCase),
            $"Initial Catalog must be {Catalog}.");
        Require(builder.IntegratedSecurity, "Integrated Security must be enabled.");
        Require(builder.UserID.Length == 0 && builder.Password.Length == 0,
            "SQL credentials are not allowed.");
        Require(builder.Encrypt != SqlConnectionEncryptOption.Optional, "Encryption must be required.");
        Require(!builder.TrustServerCertificate, "The server certificate must be validated.");
        Require(builder.AttachDBFilename.Length == 0, "Attaching database files is not allowed.");

        return connectionString;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"{EnvironmentVariable} rejected: {message}");
        }
    }
}
