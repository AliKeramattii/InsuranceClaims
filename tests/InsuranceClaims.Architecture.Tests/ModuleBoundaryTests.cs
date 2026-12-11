using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace InsuranceClaims.Architecture.Tests;

public sealed class ModuleBoundaryTests
{
    private const string HostProject = "src/Web/InsuranceClaims.Host/InsuranceClaims.Host.csproj";
    private const string ClientProject = "src/Web/InsuranceClaims.Client/InsuranceClaims.Client.csproj";

    public static TheoryData<string> Modules => new(ModuleCatalog.AllowedDependencies.Keys);

    [Fact]
    public void ModuleFolders_AreExactlyTheTenApprovedModules()
    {
        string[] folders = Directory
            .GetDirectories(Path.Combine(ModuleCatalog.RepositoryRoot(), "src", "Modules"))
            .Select(path => Path.GetFileName(path)[ModuleCatalog.AssemblyPrefix.Length..])
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(10, folders.Length);
        Assert.Equal(ModuleCatalog.AllowedDependencies.Keys.Order(StringComparer.Ordinal), folders);
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void ProjectReferences_StayInsideTheApprovedMatrix(string module)
    {
        string[] references = ModuleCatalog.ProjectReferences(ModuleCatalog.ModuleProjectPath(module));

        Assert.Empty(references.Except(ModuleCatalog.AllowedAssemblies(module)));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void CompiledAssembly_UsesOnlyAllowedSolutionAssemblies(string module)
    {
        IEnumerable<string> used = ModuleCatalog.Load(module)
            .GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => name.StartsWith("InsuranceClaims.", StringComparison.Ordinal));

        Assert.Empty(used.Except(ModuleCatalog.AllowedAssemblies(module)));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void PublicTypes_AreOnlyTheEntryPointOrContracts(string module)
    {
        string root = ModuleCatalog.AssemblyPrefix + module;
        string contracts = root + ".Contracts";

        IEnumerable<string?> leaked = ModuleCatalog.Load(module)
            .GetExportedTypes()
            .Where(type => type.FullName != $"{root}.{module}Module"
                && type.Namespace != contracts
                && type.Namespace?.StartsWith(contracts + ".", StringComparison.Ordinal) != true)
            .Select(type => type.FullName);

        Assert.Empty(leaked);
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Internals_AreVisibleOnlyToTestAssemblies(string module)
    {
        IEnumerable<string> friends = ModuleCatalog.Load(module)
            .GetCustomAttributes<InternalsVisibleToAttribute>()
            .Select(attribute => attribute.AssemblyName.Split(',')[0]);

        Assert.All(friends, friend => Assert.EndsWith(".Tests", friend, StringComparison.Ordinal));
    }

    [Fact]
    public void Host_ComposesEveryModule()
    {
        string[] references = ModuleCatalog.ProjectReferences(HostProject);

        Assert.Empty(ModuleCatalog.AllowedDependencies.Keys
            .Select(module => ModuleCatalog.AssemblyPrefix + module)
            .Except(references));
    }

    [Fact]
    public void Client_DoesNotReferenceServerProjects()
    {
        Assert.Empty(ModuleCatalog.ProjectReferences(ClientProject));
    }
}
