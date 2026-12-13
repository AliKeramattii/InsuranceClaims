using InsuranceClaims.Host.Persistence;
using Microsoft.Data.SqlClient;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Reads the catalog of the real database after the migrations have run.</summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlSchemaTests(SqlSchemaFixture schema)
{
    [Fact]
    public async Task Database_ContainsExactlyTheApprovedTablesInDbo()
    {
        List<string> actual = await ListAsync(
            "SELECT SCHEMA_NAME(schema_id) + '.' + name FROM sys.tables WHERE is_ms_shipped = 0;");

        IEnumerable<string> expected = ExpectedSchema.Tables.Concat(ExpectedSchema.HistoryTables)
            .Select(table => "dbo." + table);

        Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task EveryOwner_RecordedExactlyItsMigrations()
    {
        foreach (string prefix in ExpectedSchema.Prefixes)
        {
            List<string> applied = await ListAsync(
                $"SELECT MigrationId FROM dbo.[{prefix}MigrationsHistory] ORDER BY MigrationId;");

            // The timestamp is dropped; the names and their order are fixed.
            Assert.Equal(ExpectedSchema.Migrations[prefix], applied.Select(id => id[(id.IndexOf('_') + 1)..]));
        }
    }

    [Fact]
    public async Task Migrate_WhenAlreadyCurrent_ChangesNothing()
    {
        string connectionString = schema.RequireConnectionString();
        const string Snapshot =
            "SELECT name + '|' + CONVERT(varchar(33), modify_date, 126) FROM sys.objects WHERE is_ms_shipped = 0;";
        List<string> before = await ListAsync(Snapshot);

        await DatabaseSchema.MigrateAsync(connectionString, TestContext.Current.CancellationToken);

        Assert.Equal(
            before.Order(StringComparer.Ordinal),
            (await ListAsync(Snapshot)).Order(StringComparer.Ordinal));
    }

    /// <summary>Drops and recreates the tables, so it runs only against the disposable test catalog.</summary>
    [Fact]
    public async Task Migrations_CanBeRevertedAndAppliedAgain()
    {
        string connectionString = schema.RequireConnectionString();
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        try
        {
            await DatabaseSchema.RevertAsync(connectionString, cancellationToken);

            List<string> remaining = await ListAsync("SELECT name FROM sys.tables WHERE is_ms_shipped = 0;");
            Assert.Equal(
                ExpectedSchema.HistoryTables.Order(StringComparer.Ordinal),
                remaining.Order(StringComparer.Ordinal));
        }
        finally
        {
            await DatabaseSchema.MigrateAsync(connectionString, cancellationToken);
        }

        Assert.Equal(
            ExpectedSchema.Tables.Length + ExpectedSchema.HistoryTables.Length,
            (await ListAsync("SELECT name FROM sys.tables WHERE is_ms_shipped = 0;")).Count);
    }

    [Fact]
    public async Task Columns_UseNoFloatingPointOrMoneyType()
    {
        Assert.Empty(await ListAsync(
            """
            SELECT t.name + '.' + c.name
            FROM sys.columns AS c
            JOIN sys.tables AS t ON t.object_id = c.object_id
            WHERE TYPE_NAME(c.user_type_id) IN ('float', 'real', 'money', 'smallmoney');
            """));
    }

    [Fact]
    public async Task EveryInstantColumn_HasATrustedUtcConstraint()
    {
        const string Instants =
            """
            SELECT t.name + '.' + c.name
            FROM sys.columns AS c
            JOIN sys.tables AS t ON t.object_id = c.object_id
            WHERE TYPE_NAME(c.user_type_id) = 'datetimeoffset'
            """;

        Assert.NotEmpty(await ListAsync(Instants + ";"));
        Assert.Empty(await ListAsync(Instants +
            """
             AND NOT EXISTS (
                SELECT 1 FROM sys.check_constraints AS k
                WHERE k.parent_object_id = t.object_id
                  AND k.name = 'CK_' + t.name + '_' + c.name + '_Utc'
                  AND k.is_disabled = 0 AND k.is_not_trusted = 0);
            """));
    }

    [Fact]
    public async Task ForeignKeys_AreEnforcedAndNeverCascade()
    {
        Assert.Empty(await ListAsync(
            """
            SELECT name FROM sys.foreign_keys
            WHERE delete_referential_action <> 0 OR update_referential_action <> 0
               OR is_disabled = 1 OR is_not_trusted = 1;
            """));
    }

    [Fact]
    public async Task CrossModuleForeignKeys_AreExactlyTheApprovedOnes()
    {
        List<string> keys = await ListAsync(
            """
            SELECT p.name + '(' + STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY k.constraint_column_id)
                   + ') -> ' + r.name
            FROM sys.foreign_keys AS f
            JOIN sys.tables AS p ON p.object_id = f.parent_object_id
            JOIN sys.tables AS r ON r.object_id = f.referenced_object_id
            JOIN sys.foreign_key_columns AS k ON k.constraint_object_id = f.object_id
            JOIN sys.columns AS c ON c.object_id = k.parent_object_id AND c.column_id = k.parent_column_id
            WHERE LEFT(p.name, CHARINDEX('_', p.name)) <> LEFT(r.name, CHARINDEX('_', r.name))
            GROUP BY f.object_id, p.name, r.name;
            """);

        Assert.Equal(ExpectedSchema.CrossModuleForeignKeys, keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AuditTable_HasTheEnabledAppendOnlyTrigger()
    {
        Assert.Equal(["TR_Aud_AuditEnvelope_AppendOnly"], await ListAsync(
            """
            SELECT name FROM sys.triggers
            WHERE parent_id = OBJECT_ID(N'dbo.Aud_AuditEnvelope')
              AND is_disabled = 0 AND is_instead_of_trigger = 1;
            """));
    }

    private async Task<List<string>> ListAsync(string sql)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using SqlConnection connection = await schema.OpenAsync();
        await using SqlCommand command = new(sql, connection);
        await using SqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        List<string> values = [];
        while (await reader.ReadAsync(cancellationToken))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
