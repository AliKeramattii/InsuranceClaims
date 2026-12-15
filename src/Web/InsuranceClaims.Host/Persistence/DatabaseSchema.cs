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

namespace InsuranceClaims.Host.Persistence;

/// <summary>
/// The one ordered path that builds the database. Owners are applied in dependency order because
/// foreign keys follow the approved module matrix. The application never migrates on startup.
/// </summary>
internal static class DatabaseSchema
{
    private static readonly Func<string, string?, CancellationToken, Task>[] InDependencyOrder =
    [
        IamModule.MigrateIamSchemaAsync,
        OrgModule.MigrateOrgSchemaAsync,
        CfgModule.MigrateCfgSchemaAsync,
        CaseModule.MigrateCaseSchemaAsync,
        AsmModule.MigrateAsmSchemaAsync,
        DocModule.MigrateDocSchemaAsync,
        ClmModule.MigrateClmSchemaAsync,
        AudModule.MigrateAudSchemaAsync,
        MigrateOperationsSchemaAsync,
        NtfModule.MigrateNtfSchemaAsync,
    ];

    internal static async Task MigrateAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        foreach (Func<string, string?, CancellationToken, Task> migrate in InDependencyOrder)
        {
            await migrate(connectionString, null, cancellationToken);
        }
    }

    /// <summary>Drops every table the migrations created. For disposable test databases only.</summary>
    internal static async Task RevertAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        foreach (Func<string, string?, CancellationToken, Task> migrate in InDependencyOrder.Reverse())
        {
            await migrate(connectionString, "0", cancellationToken);
        }
    }

    private static Task MigrateOperationsSchemaAsync(
        string connectionString,
        string? targetMigration,
        CancellationToken cancellationToken) =>
        ModulePersistence.MigrateAsync(
            OperationsDbContext.Create(connectionString), targetMigration, cancellationToken);
}
