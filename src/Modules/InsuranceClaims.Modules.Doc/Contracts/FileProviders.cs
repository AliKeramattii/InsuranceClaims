namespace InsuranceClaims.Modules.Doc.Contracts;

/// <summary>
/// Private storage of file bytes (ADR-210). Nothing in it has a URL: only the backend reads it, and
/// only after checking the caller's right. A reference starts with the owning tenant.
/// An implementation that is not configured is never used: the API answers 503 instead.
/// </summary>
public interface IPrivateFileStore
{
    bool IsConfigured { get; }

    /// <summary>Stores a new object. It never overwrites one.</summary>
    Task SaveAsync(string storageRef, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>Null if there is no such object.</summary>
    Task<byte[]?> ReadAsync(string storageRef, CancellationToken cancellationToken);

    Task DeleteAsync(string storageRef, CancellationToken cancellationToken);
}

/// <summary>
/// Inspects an uploaded file. The file stays in quarantine unless this reports it clean and says
/// where the evidence of that inspection is.
/// </summary>
public interface IFileScanner
{
    bool IsConfigured { get; }

    Task<FileScanResult> ScanAsync(
        ReadOnlyMemory<byte> content, string mediaType, CancellationToken cancellationToken);
}

public enum FileScanVerdict
{
    /// <summary>No result: the file stays in quarantine.</summary>
    Unknown,

    Clean,

    /// <summary>The file stays in quarantine for good.</summary>
    Rejected,
}

/// <param name="Verdict">What the scanner found.</param>
/// <param name="EvidenceRef">The scanner's reference to this inspection: ASCII, at most 256 characters.</param>
public sealed record FileScanResult(FileScanVerdict Verdict, string? EvidenceRef)
{
    public static FileScanResult NoResult { get; } = new(FileScanVerdict.Unknown, null);
}
