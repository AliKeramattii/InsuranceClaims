using InsuranceClaims.Modules.Asm;
using InsuranceClaims.Modules.Aud;
using InsuranceClaims.Modules.Case;
using InsuranceClaims.Modules.Cfg;
using InsuranceClaims.Modules.Clm;
using InsuranceClaims.Modules.Doc;
using InsuranceClaims.Modules.Iam;
using InsuranceClaims.Modules.Ntf;
using InsuranceClaims.Modules.Org;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace InsuranceClaims.Host.Persistence;

/// <summary>
/// The one ordered path that builds the database. Owners are applied in dependency order because
/// foreign keys follow the approved module matrix. The application never migrates on startup.
/// </summary>
internal static class DatabaseSchema
{
    private static readonly (string Prefix, Func<string, string?, CancellationToken, Task> Migrate)[] InDependencyOrder =
    [
        ("Iam_", IamModule.MigrateIamSchemaAsync),
        ("Org_", OrgModule.MigrateOrgSchemaAsync),
        ("Cfg_", CfgModule.MigrateCfgSchemaAsync),
        ("Case_", CaseModule.MigrateCaseSchemaAsync),
        ("Asm_", AsmModule.MigrateAsmSchemaAsync),
        ("Doc_", DocModule.MigrateDocSchemaAsync),
        ("Clm_", ClmModule.MigrateClmSchemaAsync),
        ("Aud_", AudModule.MigrateAudSchemaAsync),
        (OperationsDbContext.TablePrefix, MigrateOperationsSchemaAsync),
        ("Ntf_", NtfModule.MigrateNtfSchemaAsync),
    ];

    internal static string GenerateIdempotentScript(IServiceProvider scope) =>
        string.Join(Environment.NewLine, InDependencyOrder.Select(owner =>
        {
            var resolve = scope.GetRequiredKeyedService<Func<IServiceProvider, DbContext>>(owner.Prefix);
            return resolve(scope).GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        }));

    internal static async Task MigrateAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        foreach (var owner in InDependencyOrder)
        {
            await owner.Migrate(connectionString, null, cancellationToken);
        }
    }

    /// <summary>Drops every table the migrations created. For disposable test databases only.</summary>
    internal static async Task RevertAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        foreach (var owner in InDependencyOrder.Reverse())
        {
            await owner.Migrate(connectionString, "0", cancellationToken);
        }
    }

    private static Task MigrateOperationsSchemaAsync(
        string connectionString,
        string? targetMigration,
        CancellationToken cancellationToken) =>
        ModulePersistence.MigrateAsync(
            OperationsDbContext.Create(connectionString), targetMigration, cancellationToken);
}
