using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using InsuranceClaims.Modules.Rpt.Contracts;

namespace InsuranceClaims.Host.Providers;

internal sealed class PrivatePdf : IPrivateReportPdf
{
    private readonly string executable;
    private readonly SemaphoreSlim capacity = new(1, 1);

    internal PrivatePdf(IConfiguration configuration)
    {
        executable = configuration["Reports:Pdf:Worker"] ?? "";
        if (!Path.IsPathFullyQualified(executable) || Path.GetFileName(executable) != "PrivatePdf.exe"
            || !File.Exists(executable) || configuration["Reports:Pdf:Sha256"] != Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(executable))))
            throw new InvalidOperationException("Invalid PDF worker configuration.");
    }

    public async Task<byte[]> RenderAsync(string staticHtml, CancellationToken token)
    {
        if (Encoding.UTF8.GetByteCount(staticHtml) > 2097152 || !await capacity.WaitAsync(0, token)) return [];
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var start = new ProcessStartInfo(executable)
            {
                WorkingDirectory = Path.GetDirectoryName(executable)!,
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true, StandardInputEncoding = new UTF8Encoding(false),
            };
            start.Environment.Clear();
            foreach (string variable in new[] { "SystemRoot", "TEMP", "TMP", "LOCALAPPDATA", "USERPROFILE", "ProgramFiles" })
                if (Environment.GetEnvironmentVariable(variable) is string value) start.Environment[variable] = value;
            using var process = Process.Start(start)!;
            using var stop = timeout.Token.Register(() =>
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            });
            try
            {
                var discard = process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token);
                await process.StandardInput.WriteAsync(staticHtml.AsMemory(), timeout.Token);
                process.StandardInput.Close();
                using var output = new MemoryStream();
                byte[] chunk = new byte[65536];
                int read;
                while ((read = await process.StandardOutput.BaseStream.ReadAsync(chunk, timeout.Token)) > 0)
                {
                    if (output.Length + read > 16777216) return [];
                    output.Write(chunk, 0, read);
                }
                await process.WaitForExitAsync(timeout.Token);
                await discard;
                return process.ExitCode == 0 ? output.ToArray() : [];
            }
            finally { if (!process.HasExited) timeout.Cancel(); }
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is IOException or OperationCanceledException
            or System.ComponentModel.Win32Exception or InvalidOperationException) { return []; }
        finally { capacity.Release(); }
    }
}
