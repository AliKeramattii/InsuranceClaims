using System.Net;
using System.Security.Cryptography;
using InsuranceClaims.Modules.Doc.Contracts;
using Microsoft.AspNetCore.DataProtection;

namespace InsuranceClaims.Host.Providers;

internal sealed class PrivateFiles(Gateway gateway, IDataProtectionProvider keys) : IPrivateFileStore
{
    public bool IsConfigured => true;

    private static string PathOf(string reference) =>
        reference.Split('/') is [string tenant, string file] && tenant.Length == 32 && file.Length == 32
            && tenant.All(char.IsAsciiHexDigitLower) && file.All(char.IsAsciiHexDigitLower)
                ? "v1/objects/" + reference : throw new ArgumentException("Invalid private object reference.");

    private IDataProtector Protector(string path) => keys.CreateProtector("InsuranceClaims.PrivateFiles.v1", path);

    public async Task SaveAsync(string storageRef, ReadOnlyMemory<byte> content, CancellationToken token)
    {
        var path = PathOf(storageRef);
        if (content.Length is 0 or > 10485760) throw new ArgumentException("Invalid file size.");
        token.ThrowIfCancellationRequested();
        await gateway.SendAsync(HttpMethod.Put, path, new ByteArrayContent(Protector(path).Protect(content.ToArray())),
            HttpStatusCode.Created, token);
    }

    public async Task<byte[]?> ReadAsync(string storageRef, CancellationToken token)
    {
        var path = PathOf(storageRef);
        byte[] bytes = await gateway.SendAsync(HttpMethod.Get, path, null, HttpStatusCode.OK, token);
        return Protector(path).Unprotect(bytes);
    }

    public async Task DeleteAsync(string storageRef, CancellationToken token) =>
        await gateway.SendAsync(HttpMethod.Delete, PathOf(storageRef), null, HttpStatusCode.NoContent, token);
}

internal sealed class PrivateScanner(Gateway gateway) : IFileScanner
{
    public bool IsConfigured => true;

    public async Task<FileScanResult> ScanAsync(ReadOnlyMemory<byte> content, string mediaType, CancellationToken token)
    {
        if (content.Length is 0 or > 10485760 || mediaType is not ("image/png" or "image/jpeg" or "application/pdf"))
            return FileScanResult.NoResult;
        string digest = Convert.ToHexString(SHA256.HashData(content.Span));
        using var body = new ReadOnlyMemoryContent(content);
        body.Headers.ContentType = new(mediaType);
        try
        {
            var result = await gateway.PostAsync("v1/scan", body, token);
            if (Gateway.Field(result, "sha256") != digest || !Guid.TryParseExact(Gateway.Field(result, "evidence"), "N", out var id)
                || id == Guid.Empty) return FileScanResult.NoResult;
            string reference = $"scan:{id:N}:{digest}";
            return Gateway.Field(result, "status") switch
            {
                "clean" => new(FileScanVerdict.Clean, reference),
                "infected" => new(FileScanVerdict.Rejected, reference),
                _ => FileScanResult.NoResult,
            };
        }
        catch (InvalidOperationException) { return FileScanResult.NoResult; }
    }
}
