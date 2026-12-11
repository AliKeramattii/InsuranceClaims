using System.Reflection;
using System.Xml.Linq;

namespace InsuranceClaims.Architecture.Tests;

/// <summary>The approved module set and dependency matrix (docs/16-MODULE_ARCHITECTURE.md, AP-02).</summary>
internal static class ModuleCatalog
{
    internal const string AssemblyPrefix = "InsuranceClaims.Modules.";

    internal static readonly IReadOnlyDictionary<string, string[]> AllowedDependencies =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["Iam"] = [],
            ["Org"] = ["Iam"],
            ["Case"] = ["Iam", "Org"],
            ["Asm"] = ["Iam", "Org", "Case"],
            ["Doc"] = ["Iam", "Org", "Case", "Asm"],
            ["Clm"] = ["Iam", "Org", "Case", "Asm", "Doc"],
            ["Cfg"] = ["Iam", "Org"],
            ["Ntf"] = ["Iam", "Org"],
            ["Aud"] = ["Iam", "Org"],
            ["Rpt"] = ["Iam", "Org"],
        };

    internal static IEnumerable<string> AllowedAssemblies(string module) =>
        AllowedDependencies[module].Select(dependency => AssemblyPrefix + dependency);

    internal static Assembly Load(string module) => Assembly.Load(AssemblyPrefix + module);

    internal static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "InsuranceClaims.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("InsuranceClaims.slnx was not found above the test output directory.");
    }

    /// <summary>Names of the projects a project file references directly.</summary>
    internal static string[] ProjectReferences(string projectPathFromRoot) =>
        XDocument.Load(Path.Combine(RepositoryRoot(), projectPathFromRoot))
            .Descendants("ProjectReference")
            .Select(reference => Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value.Replace('\\', '/')))
            .ToArray();

    internal static string ModuleProjectPath(string module) =>
        $"src/Modules/{AssemblyPrefix}{module}/{AssemblyPrefix}{module}.csproj";
}
