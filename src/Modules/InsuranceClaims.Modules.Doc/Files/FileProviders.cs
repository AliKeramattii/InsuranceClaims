using InsuranceClaims.Modules.Doc.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace InsuranceClaims.Modules.Doc.Files;

/// <summary>
/// No real storage or scanner has been chosen (ADR-210). Without one, files are refused. The Dev
/// stand-ins are for a developer's own machine only: each is off unless switched on, and switching
/// either on outside Development stops the application (as ADR-254 does for SMS and CAPTCHA).
/// </summary>
internal static class DevFileProviders
{
    internal const string StoreSetting = "Files:UseDevLocalStore";
    internal const string StorePathSetting = "Files:DevStorePath";
    internal const string ScannerSetting = "Files:UseDevScanner";

    internal static void EnsureAllowed(IConfiguration configuration, IHostEnvironment environment)
    {
        foreach (string setting in (string[])[StoreSetting, ScannerSetting])
        {
            if (IsOn(configuration, setting) && !environment.IsDevelopment())
            {
                throw new InvalidOperationException($"'{setting}' is allowed only in the Development environment.");
            }
        }
    }

    internal static IPrivateFileStore ChooseStore(IConfiguration configuration, IHostEnvironment environment)
    {
        EnsureAllowed(configuration, environment);
        if (!IsOn(configuration, StoreSetting))
        {
            return new UnconfiguredFileStore();
        }

        string root = configuration[StorePathSetting] is { Length: > 0 } configured
            ? configured
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "InsuranceClaims", "DevFiles");
        return new DevLocalFileStore(root, environment.ContentRootPath);
    }

    internal static IFileScanner ChooseScanner(IConfiguration configuration, IHostEnvironment environment)
    {
        EnsureAllowed(configuration, environment);
        return IsOn(configuration, ScannerSetting) ? new DevFileScanner() : new UnconfiguredFileScanner();
    }

    /// <summary>
    /// A file the Dev stand-in called clean was never really scanned, so its mark releases nothing
    /// outside Development, for example after a developer's data was copied to another environment.
    /// </summary>
    internal static bool IsDevScanOutsideDevelopment(string? evidenceRef, IHostEnvironment environment) =>
        !environment.IsDevelopment()
        && evidenceRef?.StartsWith(DevFileScanner.EvidencePrefix, StringComparison.Ordinal) == true;

    private static bool IsOn(IConfiguration configuration, string setting) =>
        string.Equals(configuration[setting], "true", StringComparison.OrdinalIgnoreCase);
}

internal sealed class UnconfiguredFileStore : IPrivateFileStore
{
    private const string Message = "No private file store is configured.";

    public bool IsConfigured => false;

    public Task SaveAsync(string storageRef, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        throw new InvalidOperationException(Message);

    public Task<byte[]?> ReadAsync(string storageRef, CancellationToken cancellationToken) =>
        throw new InvalidOperationException(Message);

    public Task DeleteAsync(string storageRef, CancellationToken cancellationToken) =>
        throw new InvalidOperationException(Message);
}

internal sealed class UnconfiguredFileScanner : IFileScanner
{
    public bool IsConfigured => false;

    public Task<FileScanResult> ScanAsync(
        ReadOnlyMemory<byte> content, string mediaType, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("No file scanner is configured.");
}

/// <summary>
/// Development only. A folder on this machine, never inside the application's own folder, so nothing
/// in it can be served as a static file. It does not encrypt.
/// </summary>
internal sealed class DevLocalFileStore : IPrivateFileStore
{
    private readonly string root;

    internal DevLocalFileStore(string folder, string applicationFolder)
    {
        if (!Path.IsPathFullyQualified(folder))
        {
            throw new InvalidOperationException($"'{DevFileProviders.StorePathSetting}' must be a full path.");
        }

        root = WithSeparator(Path.GetFullPath(folder));
        // wwwroot is inside the application folder.
        if (root.StartsWith(WithSeparator(Path.GetFullPath(applicationFolder)), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"'{DevFileProviders.StorePathSetting}' must be outside the application folder.");
        }
    }

    public bool IsConfigured => true;

    public async Task SaveAsync(string storageRef, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        string path = PathOf(storageRef);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using FileStream file = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await file.WriteAsync(content, cancellationToken);
    }

    public async Task<byte[]?> ReadAsync(string storageRef, CancellationToken cancellationToken)
    {
        string path = PathOf(storageRef);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken) : null;
    }

    public Task DeleteAsync(string storageRef, CancellationToken cancellationToken)
    {
        string path = PathOf(storageRef);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    /// <summary>Only the exact form the product makes, so a reference can never leave the folder.</summary>
    private string PathOf(string storageRef) =>
        storageRef.Split('/') is [string tenant, string file] && IsIdentifier(tenant) && IsIdentifier(file)
            ? Path.Combine(root, tenant, file)
            : throw new ArgumentException("Not a storage reference.", nameof(storageRef));

    private static bool IsIdentifier(string part) =>
        part.Length == 32 && part.All(char.IsAsciiHexDigitLower);

    private static string WithSeparator(string path) =>
        Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar;
}

/// <summary>
/// Development only. Not a malware scanner: it calls every file clean except one containing the
/// harmless EICAR test text, so that the refusal can be tried.
/// </summary>
internal sealed class DevFileScanner : IFileScanner
{
    internal const string EvidencePrefix = "dev-scanner:";
    internal const string CleanEvidence = EvidencePrefix + "not-a-real-scan";
    internal const string RejectedEvidence = EvidencePrefix + "eicar-test-text";

    private static ReadOnlySpan<byte> TestText => "EICAR-STANDARD-ANTIVIRUS-TEST-FILE"u8;

    public bool IsConfigured => true;

    public Task<FileScanResult> ScanAsync(
        ReadOnlyMemory<byte> content, string mediaType, CancellationToken cancellationToken) =>
        Task.FromResult(content.Span.IndexOf(TestText) >= 0
            ? new FileScanResult(FileScanVerdict.Rejected, RejectedEvidence)
            : new FileScanResult(FileScanVerdict.Clean, CleanEvidence));
}
