using InsuranceClaims.Host.Persistence;
using Microsoft.Data.SqlClient;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Tests that share the schema run one at a time.</summary>
[CollectionDefinition(Name)]
public sealed class SqlSchemaCollection : ICollectionFixture<SqlSchemaFixture>
{
    internal const string Name = "SQL schema";
}

/// <summary>
/// Applies the migrations to InsuranceClaims_Test once, through the same path the application uses.
/// Does nothing when IC_TEST_SQL is not set; the tests then report themselves as skipped.
/// </summary>
public sealed class SqlSchemaFixture : IAsyncLifetime
{
    private string? connectionString;

    public async ValueTask InitializeAsync()
    {
        string? configured = Environment.GetEnvironmentVariable(SqlTestTarget.EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(configured))
        {
            return;
        }

        connectionString = SqlTestTarget.Validate(configured);
        await DatabaseSchema.MigrateAsync(connectionString, TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    internal string RequireConnectionString()
    {
        Assert.SkipWhen(connectionString is null,
            $"{SqlTestTarget.EnvironmentVariable} is not set. Run scripts/Test-SqlIntegration.ps1 as IC_Developer.");
        return connectionString!;
    }

    internal async Task<SqlConnection> OpenAsync()
    {
        SqlConnection connection = new(RequireConnectionString());
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }
}
