using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Shared.Persistence;

/// <summary>
/// Technical conventions every table owner applies: tables in <c>dbo</c> with the owner prefix,
/// one migration history per owner, SQL Server 2019 feature level (ADR-199), UTC instants,
/// caller-assigned identifiers and no cascading deletes.
/// </summary>
internal static class ModulePersistence
{
    internal const string ConnectionStringName = "InsuranceClaims";
    internal const string Schema = "dbo";
    internal const int CompatibilityLevel = 150;

    /// <summary>Used only by the EF tools, which build the model without opening a connection.</summary>
    internal const string DesignTimeConnectionString =
        "Server=design-time.invalid;Database=DesignTimeOnly;Integrated Security=True";

    internal static string HistoryTable(string tablePrefix) => tablePrefix + "MigrationsHistory";

    internal static DbContextOptions<TContext> Options<TContext>(string connectionString, string tablePrefix)
        where TContext : DbContext
    {
        DbContextOptionsBuilder<TContext> builder = new();
        builder.UseSqlServer(connectionString, sql => Configure(sql, tablePrefix));
        return builder.Options;
    }

    /// <summary>For contexts that must share one connection, and therefore one transaction.</summary>
    internal static DbContextOptions<TContext> Options<TContext>(DbConnection connection, string tablePrefix)
        where TContext : DbContext
    {
        DbContextOptionsBuilder<TContext> builder = new();
        builder.UseSqlServer(connection, sql => Configure(sql, tablePrefix));
        return builder.Options;
    }

    /// <summary>
    /// Registers the context. The connection string is read when the context is first used, so the
    /// host starts without a database and any data access fails closed until one is configured.
    /// </summary>
    internal static IServiceCollection AddModuleDbContext<TContext>(this IServiceCollection services, string tablePrefix)
        where TContext : DbContext =>
        services.AddKeyedSingleton<Func<IServiceProvider, DbContext>>(tablePrefix, scope => scope.GetRequiredService<TContext>())
        .AddDbContext<TContext>((provider, options) =>
        {
            string? connectionString = provider.GetRequiredService<IConfiguration>()
                .GetConnectionString(ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    $"Connection string '{ConnectionStringName}' is not configured. Set it with User Secrets.");
            }

            options.UseSqlServer(connectionString, sql => Configure(sql, tablePrefix));
        });

    /// <summary>Migrates to <paramref name="targetMigration"/>; null means latest and "0" reverts all.</summary>
    internal static async Task MigrateAsync(DbContext context, string? targetMigration, CancellationToken cancellationToken)
    {
        await using (context)
        {
            await context.GetService<IMigrator>().MigrateAsync(targetMigration, cancellationToken);
        }
    }

    /// <summary>Call last in <c>OnModelCreating</c>, after all entities are configured.</summary>
    internal static void ApplyModuleConventions(this ModelBuilder modelBuilder, string tablePrefix)
    {
        modelBuilder.HasDefaultSchema(Schema);

        foreach (IMutableEntityType entity in modelBuilder.Model.GetEntityTypes())
        {
            string table = tablePrefix + entity.ClrType.Name;
            entity.SetTableName(table);

            foreach (IMutableForeignKey foreignKey in entity.GetForeignKeys())
            {
                foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
            }

            foreach (IMutableProperty property in entity.GetProperties())
            {
                if (property.ClrType == typeof(Guid) && property.IsPrimaryKey())
                {
                    property.ValueGenerated = ValueGenerated.Never;
                }

                // System instants are stored in UTC (ADR-044); the database rejects any other offset.
                if ((Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) == typeof(DateTimeOffset))
                {
                    entity.AddCheckConstraint(
                        $"CK_{table}_{property.Name}_Utc",
                        $"DATEPART(tzoffset, [{property.Name}]) = 0");
                }
            }
        }
    }

    /// <summary>A short ASCII code such as a state or kind.</summary>
    internal static PropertyBuilder<TProperty> IsCode<TProperty>(this PropertyBuilder<TProperty> property, int length = 32) =>
        property.HasMaxLength(length).IsUnicode(false);

    /// <summary>A SHA-256 sized digest or keyed verifier.</summary>
    internal static PropertyBuilder<TProperty> IsDigest<TProperty>(this PropertyBuilder<TProperty> property) =>
        property.HasMaxLength(32).IsFixedLength();

    private static void Configure(
        Microsoft.EntityFrameworkCore.Infrastructure.SqlServerDbContextOptionsBuilder sql,
        string tablePrefix)
    {
        sql.UseCompatibilityLevel(CompatibilityLevel);
        sql.MigrationsHistoryTable(HistoryTable(tablePrefix), Schema);
    }
}
