using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace InsuranceClaims.Modules.Iam.Authentication;

/// <summary>
/// Phone numbers are stored encrypted (AES-256-GCM, bound to their row) and, for comparison, as a
/// keyed digest. Both keys are derived from one secret that lives outside the database and the
/// repository: User Secrets in Development. Losing it makes the stored numbers unreadable.
/// </summary>
internal sealed class PhoneProtector(IConfiguration configuration)
{
    internal const string KeySetting = "Identity:PhoneProtectionKey";

    private const byte Version = 1;
    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private const int HeaderBytes = 1 + NonceBytes + TagBytes;

    internal bool IsConfigured => TryMasterKey(out _);

    internal byte[] Protect(Guid phoneCredentialId, string phone)
    {
        byte[] clear = Encoding.UTF8.GetBytes(phone);
        byte[] result = new byte[HeaderBytes + clear.Length];
        result[0] = Version;
        Span<byte> nonce = result.AsSpan(1, NonceBytes);
        RandomNumberGenerator.Fill(nonce);

        using AesGcm cipher = new(DerivedKey("ic.phone.encrypt.v1"), TagBytes);
        cipher.Encrypt(
            nonce, clear, result.AsSpan(HeaderBytes), result.AsSpan(1 + NonceBytes, TagBytes),
            phoneCredentialId.ToByteArray());
        return result;
    }

    /// <summary>Throws if the value was changed, belongs to another row or was made with another key.</summary>
    internal string Unprotect(Guid phoneCredentialId, ReadOnlySpan<byte> stored)
    {
        if (stored.Length <= HeaderBytes || stored[0] != Version)
        {
            throw new CryptographicException("Not a protected phone number.");
        }

        byte[] clear = new byte[stored.Length - HeaderBytes];
        using AesGcm cipher = new(DerivedKey("ic.phone.encrypt.v1"), TagBytes);
        cipher.Decrypt(
            stored.Slice(1, NonceBytes), stored[HeaderBytes..], stored.Slice(1 + NonceBytes, TagBytes), clear,
            phoneCredentialId.ToByteArray());
        return Encoding.UTF8.GetString(clear);
    }

    internal byte[] LookupKey(string normalizedPhone) =>
        HMACSHA256.HashData(DerivedKey("ic.phone.lookup.v1"), Encoding.UTF8.GetBytes(normalizedPhone));

    private byte[] DerivedKey(string purpose) =>
        TryMasterKey(out byte[] master)
            ? HKDF.DeriveKey(HashAlgorithmName.SHA256, master, KeyBytes, info: Encoding.ASCII.GetBytes(purpose))
            : throw new InvalidOperationException($"'{KeySetting}' is not configured.");

    private bool TryMasterKey(out byte[] key)
    {
        key = [];
        string? configured = configuration[KeySetting];
        if (string.IsNullOrWhiteSpace(configured))
        {
            return false;
        }

        byte[] buffer = new byte[configured.Length];
        if (!Convert.TryFromBase64String(configured, buffer, out int length) || length < KeyBytes)
        {
            return false;
        }

        key = buffer[..length];
        return true;
    }
}

internal static class PhoneNumbers
{
    /// <summary>
    /// What may be shown after the password: an Iranian mobile as 0912***4567, any other number by its last
    /// four digits alone.
    /// </summary>
    internal static string Mask(string normalized)
    {
        ArgumentNullException.ThrowIfNull(normalized);
        return normalized.Length == 13 && normalized.StartsWith("+989", StringComparison.Ordinal)
            ? $"0{normalized[3..6]}***{normalized[^4..]}"
            : $"***{normalized[^4..]}";
    }

    /// <summary>
    /// International form (+ and 8 to 15 digits). Accepts Persian and Arabic digits, spaces, dashes,
    /// brackets, a 00 prefix, and an Iranian mobile written as 09xxxxxxxxx.
    /// </summary>
    internal static string? Normalize(string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);
        StringBuilder text = new(typed.Length);
        foreach (char c in typed)
        {
            if (c is >= '۰' and <= '۹')
            {
                text.Append((char)('0' + (c - '۰')));
            }
            else if (c is >= '٠' and <= '٩')
            {
                text.Append((char)('0' + (c - '٠')));
            }
            else if (c is not (' ' or '-' or '(' or ')'))
            {
                text.Append(c);
            }
        }

        string value = text.ToString();
        if (value.StartsWith("00", StringComparison.Ordinal))
        {
            value = "+" + value[2..];
        }
        else if (value.Length == 11 && value.StartsWith("09", StringComparison.Ordinal))
        {
            value = "+98" + value[1..];
        }

        return value.Length is >= 9 and <= 16 && value[0] == '+' && value[1] != '0'
            && value.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0
                ? value
                : null;
    }
}
