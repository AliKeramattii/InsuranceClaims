using System.Security.Cryptography;
using System.Text;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace InsuranceClaims.Modules.Iam.Authentication;

/// <summary>
/// Salted, one-way password hashes with the ASP.NET Core <see cref="PasswordHasher{TUser}"/>
/// (PBKDF2-HMAC-SHA512, ADR-201).
/// </summary>
internal sealed class Passwords
{
    private const int Iterations = 210_000;

    // Without the characters that are easily confused when read aloud or copied by hand.
    private const string TemporaryAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";

    private readonly PasswordHasher<StaffCredential> hasher =
        new(Options.Create(new PasswordHasherOptions { IterationCount = Iterations }));

    private readonly string decoy;

    public Passwords()
    {
        decoy = Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
    }

    /// <summary>Twenty random characters, about 116 bits, in groups of five.</summary>
    internal static string NewTemporary() => string.Join('-', Enumerable.Range(0, 4)
        .Select(_ => RandomNumberGenerator.GetString(TemporaryAlphabet, 5)));

    internal string Hash(string password) => hasher.HashPassword(null!, password);

    internal PasswordVerificationResult Verify(string verifier, string password) =>
        hasher.VerifyHashedPassword(null!, verifier, password);

    /// <summary>
    /// Spends the same work as a real check when there is nothing to check against, so that response
    /// time does not tell whether a login identifier exists or is locked.
    /// </summary>
    internal void SpendVerificationTime(string password) => Verify(decoy, password);
}

/// <summary>
/// Six-digit codes. Only an HMAC of the code, keyed with a secret outside the database and bound to
/// its challenge, is stored: six digits are too few for an unkeyed hash to protect.
/// </summary>
internal sealed class OtpCodes(IConfiguration configuration)
{
    internal const string KeySetting = "Authentication:OtpKey";

    private const int MinimumKeyBytes = 32;

    /// <summary>False when no usable key is configured; sign-in is then refused.</summary>
    internal bool IsConfigured => TryKey(out _);

    internal static string NewCode() => RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");

    internal static bool IsWellFormed(string code) => code.Length == 6 && code.All(char.IsAsciiDigit);

    internal byte[] Verifier(Guid challengeId, string code)
    {
        if (!TryKey(out byte[] key))
        {
            throw new InvalidOperationException($"'{KeySetting}' is not configured.");
        }

        byte[] message = [.. challengeId.ToByteArray(), .. Encoding.ASCII.GetBytes(code)];
        return HMACSHA256.HashData(key, message);
    }

    private bool TryKey(out byte[] key)
    {
        key = [];
        string? configured = configuration[KeySetting];
        if (string.IsNullOrWhiteSpace(configured))
        {
            return false;
        }

        byte[] buffer = new byte[configured.Length];
        if (!Convert.TryFromBase64String(configured, buffer, out int length) || length < MinimumKeyBytes)
        {
            return false;
        }

        key = buffer[..length];
        return true;
    }
}
