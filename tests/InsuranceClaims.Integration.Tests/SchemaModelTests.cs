using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Cfg.Persistence;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Ntf.Persistence;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Checks on the EF model and migrations that need no database server.</summary>
public sealed class SchemaModelTests
{
    // Never opened: building a model or comparing it with a snapshot does not connect.
    private const string Offline = "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True";

    public static TheoryData<string> Owners => [.. ExpectedSchema.Prefixes];

    [Fact]
    public async Task DeploymentScriptIncludesIdempotentMigrationsInDependencyOrder()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline));
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        string script = DatabaseSchema.GenerateIdempotentScript(scope.ServiceProvider);
        string[] orderedPrefixes = ["Iam_", "Org_", "Cfg_", "Case_", "Asm_", "Doc_", "Clm_", "Aud_", "Ops_", "Ntf_"];

        int previous = -1;
        foreach (string prefix in orderedPrefixes)
        {
            int current = script.IndexOf($"[{prefix}MigrationsHistory]", StringComparison.Ordinal);
            Assert.True(current > previous, $"Missing or out of order migration history for {prefix}.");
            previous = current;
        }

        Assert.Contains("IF NOT EXISTS", script, StringComparison.Ordinal);
        Assert.DoesNotContain(Offline, script, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Owners))]
    public void Migrations_MatchTheCurrentModel(string prefix)
    {
        using DbContext context = Create(prefix);

        Assert.NotEmpty(context.Database.GetMigrations());
        Assert.False(
            context.Database.HasPendingModelChanges(),
            $"The {prefix} model changed without a migration.");
    }

    [Theory]
    [MemberData(nameof(Owners))]
    public void Migrations_MatchTheApprovedInventory(string prefix)
    {
        using DbContext context = Create(prefix);
        var names = context.Database.GetMigrations().Select(id => id[(id.IndexOf('_') + 1)..]);

        Assert.Equal(ExpectedSchema.Migrations[prefix], names);
    }

    [Theory]
    [MemberData(nameof(Owners))]
    public void FullOwnerHistory_GeneratesUpAndDownSql(string prefix)
    {
        using DbContext context = Create(prefix);
        IMigrator migrator = context.GetService<IMigrator>();
        string[] migrations = [.. context.Database.GetMigrations()];
        string history = $"[dbo].[{prefix}MigrationsHistory]";
        string up = migrator.GenerateScript();
        string down = migrator.GenerateScript(migrations[^1], Migration.InitialDatabase);

        Assert.All(migrations, id =>
        {
            Assert.Contains($"INSERT INTO {history} ([MigrationId], [ProductVersion])", up, StringComparison.Ordinal);
            Assert.Contains($"VALUES (N'{id}',", up, StringComparison.Ordinal);
            Assert.Contains($"DELETE FROM {history}{Environment.NewLine}WHERE [MigrationId] = N'{id}';", down, StringComparison.Ordinal);
        });
    }

    [Theory]
    [MemberData(nameof(Owners))]
    public void Tables_AreInDboWithTheOwnerPrefix(string prefix)
    {
        using DbContext context = Create(prefix);

        Assert.All(context.Model.GetEntityTypes(), entity =>
        {
            Assert.Equal("dbo", entity.GetSchema());
            Assert.StartsWith(prefix, entity.GetTableName(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Model_ContainsExactlyTheApprovedTables()
    {
        List<string> tables = [];
        foreach (string prefix in ExpectedSchema.Prefixes)
        {
            using DbContext context = Create(prefix);
            tables.AddRange(context.Model.GetEntityTypes().Select(entity => entity.GetTableName()!));
        }

        Assert.Equal(ExpectedSchema.Tables, tables.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("Iam_", "AddPlatformOrganizationSessions", "IndexOrganizationSessions", "CREATE INDEX", "DROP INDEX")]
    [InlineData("Iam_", "IndexOrganizationSessions", "AddTemporaryStaffPassword", "ADD [TemporaryPasswordExpiresAt] datetimeoffset NULL", "DROP COLUMN [TemporaryPasswordExpiresAt]")]
    [InlineData("Org_", "AddOrganizationAuthorityDelegations", "AddOrganizationAccessHistory", "CREATE TABLE", "DROP TABLE")]
    [InlineData("Org_", "AddOrganizationAccessHistory", "AddBrokerageSubscriptionRecords", "CREATE TABLE [dbo].[Org_SubscriptionRecord]", "DROP TABLE [dbo].[Org_SubscriptionRecord]")]
    [InlineData("Asm_", "PinReportAttachmentVersions", "AddVehicleDamageItems", "ADD [DamageItemsJson] nvarchar(max) NULL", "DROP COLUMN [DamageItemsJson]")]
    [InlineData("Asm_", "AddAssessmentRoundResolution", "PinReportAttachmentVersions", "ADD [DocumentVersionId] uniqueidentifier NULL", "DROP COLUMN [DocumentVersionId]")]
    [InlineData("Clm_", "LinkClaimReplacements", "AddClaimPolicySlot", "ADD CONSTRAINT [CK_Clm_ClaimVersion_PolicySlot]", "DROP CONSTRAINT [CK_Clm_ClaimVersion_PolicySlot]")]
    [InlineData("Clm_", "AddClaimPolicySlot", "AddClaimDiscrepancyInvestigationsAndCancellation", "CREATE TABLE [dbo].[Clm_ClaimPaymentDiscrepancyInvestigation]", "DROP TABLE [dbo].[Clm_ClaimPaymentDiscrepancyInvestigation]")]
    [InlineData("Case_", "AddCaseIntake", "AddRepresentationTracking", "CREATE TABLE [dbo].[Case_Representation]", "DROP TABLE [dbo].[Case_Representation]")]
    [InlineData("Clm_", "AddClaimDiscrepancyInvestigationsAndCancellation", "AddRecipientAllocations", "CREATE TABLE [dbo].[Clm_RecipientAllocation]", "DROP TABLE [dbo].[Clm_RecipientAllocation]")]
    [InlineData("Asm_", "AddOfferDeclines", "AddBodilyEvents", "CREATE TABLE [dbo].[Asm_BodilyEvent]", "DROP TABLE [dbo].[Asm_BodilyEvent]")]
    [InlineData("Ops_", "InitialOperationsSchema", "ScopeInsurerMemberReceipts",
        "ALTER COLUMN [OwnerTenantId] uniqueidentifier NULL", "Organization receipt history prevents rollback.")]
    public void SelectedMigrations_GenerateForwardAndRollbackSql(
        string prefix, string previous, string current, string create, string drop)
    {
        using DbContext context = Create(prefix);
        IMigrator migrator = context.GetService<IMigrator>();
        Assert.Contains(create, migrator.GenerateScript(previous, current), StringComparison.Ordinal);
        Assert.Contains(drop, migrator.GenerateScript(current, previous), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Owners))]
    public void Columns_UseNoFloatingPointOrMoneyType(string prefix)
    {
        using DbContext context = Create(prefix);

        foreach (IProperty property in context.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
        {
            string type = property.GetColumnType();
            Assert.DoesNotContain(type, (string[])["float", "real", "money", "smallmoney"]);
        }
    }

    private static DbContext Create(string prefix) => prefix switch
    {
        "Asm_" => AsmDbContext.Create(Offline),
        "Aud_" => AudDbContext.Create(Offline),
        "Case_" => CaseDbContext.Create(Offline),
        "Cfg_" => CfgDbContext.Create(Offline),
        "Clm_" => ClmDbContext.Create(Offline),
        "Doc_" => DocDbContext.Create(Offline),
        "Iam_" => IamDbContext.Create(Offline),
        "Ntf_" => NtfDbContext.Create(Offline),
        "Ops_" => OperationsDbContext.Create(Offline),
        "Org_" => OrgDbContext.Create(Offline),
        _ => throw new ArgumentOutOfRangeException(nameof(prefix), prefix, "Unknown table owner."),
    };
}
