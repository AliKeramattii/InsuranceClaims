using System.Text;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Doc.Files;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The file providers and the rules for names and content. No database server is needed; that an
/// anonymous request gets 401 is also in <see cref="TenantApiGateTests"/>.
/// </summary>
public sealed class AttachmentGateTests
{
    // Never opened.
    private const string Offline = "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Production", true, false)]
    [InlineData("Production", false, true)]
    [InlineData("Production", true, true)]
    [InlineData("Staging", true, false)]
    [InlineData("Staging", false, true)]
    [InlineData("Test", true, true)]
    public async Task DevFileProvider_OutsideDevelopment_StopsTheStartup(string environment, bool store, bool scanner)
    {
        InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline)
            {
                Environment = environment,
                UseDevFileStore = store,
                UseDevScanner = scanner,
            }));

        Assert.Contains("only in the Development environment", failure.Message, StringComparison.Ordinal);
        Assert.Contains("Files:UseDev", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>A registered real provider must not hide a Dev switch that was left on.</summary>
    [Fact]
    public async Task DevFileSwitchOutsideDevelopment_StopsTheStartup_EvenWhenOtherProvidersAreRegistered()
    {
        using TemporaryFolder folder = new();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline)
            {
                UseDevScanner = true,
                ConfigureServices = services => services
                    .AddSingleton<IPrivateFileStore>(new DevLocalFileStore(folder.Path, AppContext.BaseDirectory))
                    .AddSingleton<IFileScanner>(new ScriptedScanner()),
            }));
    }

    [Fact]
    public async Task InDevelopment_TheDevFileProvidersAreUsed()
    {
        using TemporaryFolder folder = new();
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline)
        {
            Environment = "Development",
            UseDevFileStore = true,
            UseDevScanner = true,
            DevStorePath = folder.Path,
        });

        Assert.IsType<DevLocalFileStore>(host.Services.GetRequiredService<IPrivateFileStore>());
        Assert.IsType<DevFileScanner>(host.Services.GetRequiredService<IFileScanner>());
    }

    [Fact]
    public async Task WithNothingConfigured_BothProvidersSayNo_AndRefuseToWork()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline));
        IPrivateFileStore store = host.Services.GetRequiredService<IPrivateFileStore>();
        IFileScanner scanner = host.Services.GetRequiredService<IFileScanner>();

        Assert.False(store.IsConfigured);
        Assert.False(scanner.IsConfigured);
        InvalidOperationException noStore = await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.SaveAsync("synthetic", new byte[] { 1 }, Cancel));
        InvalidOperationException noScanner = await Assert.ThrowsAsync<InvalidOperationException>(
            () => scanner.ScanAsync(new byte[] { 1 }, "application/pdf", Cancel));
        Assert.Contains("No private file store is configured", noStore.Message, StringComparison.Ordinal);
        Assert.Contains("No file scanner is configured", noScanner.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("wwwroot")]
    [InlineData("wwwroot/files")]
    [InlineData("private/files")]
    public void DevStore_InsideTheApplicationFolder_IsRefused(string inside)
    {
        using TemporaryFolder application = new();

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
            () => new DevLocalFileStore(Path.Combine(application.Path, inside), application.Path));

        Assert.Contains("outside the application folder", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DevStore_WithARelativePath_IsRefused() =>
        Assert.Throws<InvalidOperationException>(
            () => new DevLocalFileStore("relative/files", AppContext.BaseDirectory));

    [Fact]
    public async Task DevStore_KeepsWhatItIsGiven_AndNeverOverwrites()
    {
        using TemporaryFolder folder = new();
        DevLocalFileStore store = new(folder.Path, AppContext.BaseDirectory);
        string tenant = Guid.NewGuid().ToString("N");
        string reference = $"{tenant}/{Guid.NewGuid():N}";

        await store.SaveAsync(reference, new byte[] { 1, 2, 3 }, Cancel);

        Assert.Equal([1, 2, 3], await store.ReadAsync(reference, Cancel));
        Assert.True(File.Exists(Path.Combine(folder.Path, tenant, reference.Split('/')[1])));
        await Assert.ThrowsAsync<IOException>(() => store.SaveAsync(reference, new byte[] { 9 }, Cancel));
        Assert.Equal([1, 2, 3], await store.ReadAsync(reference, Cancel));
        await store.DeleteAsync(reference, Cancel);
        Assert.Null(await store.ReadAsync(reference, Cancel));
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("0123456789abcdef0123456789abcdef/../../outside")]
    [InlineData("0123456789abcdef0123456789abcdef")]
    [InlineData("..\\..\\outside/0123456789abcdef0123456789abcdef")]
    [InlineData("0123456789abcdef0123456789abcdef/C:\\outside")]
    public async Task DevStore_AcceptsOnlyItsOwnForm_SoNothingLeavesTheFolder(string reference)
    {
        using TemporaryFolder folder = new();
        DevLocalFileStore store = new(folder.Path, AppContext.BaseDirectory);

        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveAsync(reference, new byte[] { 1 }, Cancel));
        await Assert.ThrowsAsync<ArgumentException>(() => store.ReadAsync(reference, Cancel));
    }

    [Fact]
    public async Task DevScanner_RejectsTheTestText_AndSaysItIsNotARealScan()
    {
        DevFileScanner scanner = new();

        FileScanResult clean = await scanner.ScanAsync("%PDF-synthetic"u8.ToArray(), "application/pdf", Cancel);
        FileScanResult rejected = await scanner.ScanAsync(
            Encoding.ASCII.GetBytes("%PDF- EICAR-STANDARD-ANTIVIRUS-TEST-FILE"), "application/pdf", Cancel);

        Assert.Equal(FileScanVerdict.Clean, clean.Verdict);
        Assert.Equal("dev-scanner:not-a-real-scan", clean.EvidenceRef);
        Assert.Equal(FileScanVerdict.Rejected, rejected.Verdict);
    }

    [Theory]
    [InlineData("report.pdf", "report.pdf")]
    [InlineData("../../etc/report.pdf", "report.pdf")]
    [InlineData("C:\\Users\\synthetic\\report.pdf", "report.pdf")]
    [InlineData("re\r\nport\u0000.pdf", "report.pdf")]
    // A direction override would show "fdp.exe" as "exe.pdf".
    [InlineData("synthetic\u202Efdp.exe", "syntheticfdp.exe")]
    [InlineData("گزارش\u200Cحادثه.pdf", "گزارش\u200Cحادثه.pdf")]
    [InlineData("...", null)]
    [InlineData("   ", null)]
    [InlineData("folder/", null)]
    public void FileNames_LoseEverythingUnsafe(string sent, string? kept) =>
        Assert.Equal(kept, AttachmentRules.SafeName(sent));

    [Fact]
    public void ANameThatIsTooLong_IsRefused() =>
        Assert.Null(AttachmentRules.SafeName(new string('a', 197) + ".pdf"));

    [Theory]
    [InlineData("application/pdf", true)]
    [InlineData("image/jpeg", true)]
    [InlineData("image/png", true)]
    [InlineData("IMAGE/PNG", true)]
    [InlineData("image/svg+xml", false)]
    [InlineData("text/html", false)]
    [InlineData("application/octet-stream", false)]
    [InlineData("application/zip", false)]
    [InlineData(null, false)]
    public void OnlyPdfJpegAndPng_AreAllowed(string? mediaType, bool allowed) =>
        Assert.Equal(allowed, AttachmentRules.Find(mediaType) is not null);

    [Theory]
    [InlineData("Production", "dev-scanner:not-a-real-scan", true)]
    [InlineData("Staging", "dev-scanner:not-a-real-scan", true)]
    [InlineData("Development", "dev-scanner:not-a-real-scan", false)]
    [InlineData("Production", "scanner-reference-1", false)]
    [InlineData("Production", null, false)]
    public void AFileOnlyTheDevScannerPassed_IsHeldBackOutsideDevelopment(
        string environment, string? evidence, bool heldBack) =>
        Assert.Equal(
            heldBack,
            DevFileProviders.IsDevScanOutsideDevelopment(evidence, new NamedEnvironment(environment)));

    private sealed class NamedEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

/// <summary>Answers as a test tells it to.</summary>
internal sealed class ScriptedScanner : IFileScanner
{
    internal const string Evidence = "synthetic-scan-evidence";

    internal Func<Task<FileScanResult>> Answer { get; set; } =
        () => Task.FromResult(new FileScanResult(FileScanVerdict.Clean, Evidence));

    public bool IsConfigured => true;

    public Task<FileScanResult> ScanAsync(
        ReadOnlyMemory<byte> content, string mediaType, CancellationToken cancellationToken) => Answer();
}

/// <summary>A folder of its own outside the application, deleted afterwards.</summary>
internal sealed class TemporaryFolder : IDisposable
{
    internal TemporaryFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ic-files-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    internal string Path { get; }

    internal string[] Files => Directory.GetFiles(Path, "*", SearchOption.AllDirectories);

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
