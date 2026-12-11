using InsuranceClaims.Shared.Persistence;
using Microsoft.Data.SqlClient;

namespace InsuranceClaims.Host.Bootstrap;

/// <summary>An operator command touches a database only after its name has been typed back.</summary>
internal static class TargetDatabase
{
    /// <summary>The connection string, or null after saying why the command may not go on.</summary>
    internal static string? Confirm(IConfiguration configuration, IOperatorConsole console)
    {
        string? connectionString = configuration.GetConnectionString(ModulePersistence.ConnectionStringName);
        SqlConnectionStringBuilder? target = Parse(connectionString);
        if (target is null || target.DataSource.Length == 0 || target.InitialCatalog.Length == 0)
        {
            console.WriteLine(
                $"Refused: the connection string '{ModulePersistence.ConnectionStringName}' is missing or has no server and database. Set it with User Secrets.");
            return null;
        }

        // Only these two parts: the rest of a connection string may hold a password.
        console.WriteLine($"Server:   {target.DataSource}");
        console.WriteLine($"Database: {target.InitialCatalog}");
        if (!string.Equals(
            console.Ask("Type the database name to continue").Trim(), target.InitialCatalog, StringComparison.Ordinal))
        {
            console.WriteLine("Stopped: the name does not match. Nothing was changed.");
            return null;
        }

        return connectionString;
    }

    private static SqlConnectionStringBuilder? Parse(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return null;
        }

        try
        {
            return new SqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException)
        {
            // The message would repeat part of the value.
            return null;
        }
    }
}
