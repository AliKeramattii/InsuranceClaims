using System.Globalization;
using System.Text;

namespace InsuranceClaims.Modules.Doc.Files;

/// <summary>What may be attached: three types, checked by name and by content, and a size limit.</summary>
internal static class AttachmentRules
{
    internal const int MaximumBytes = 10 * 1024 * 1024;
    internal const int MaximumNameLength = 200;
    private const char ZeroWidthNonJoiner = '‌';

    private static readonly Kind[] Allowed =
    [
        new("application/pdf", [".pdf"], "%PDF-"u8.ToArray()),
        new("image/jpeg", [".jpg", ".jpeg"], [0xFF, 0xD8, 0xFF]),
        new("image/png", [".png"], [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
    ];

    /// <summary>The allowed type with this name, or null.</summary>
    internal static Kind? Find(string? mediaType) => Allowed.FirstOrDefault(
        x => string.Equals(x.MediaType, mediaType, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The last part of the name without characters that are unsafe in a file name or that disguise
    /// it, such as direction overrides. Null if nothing usable is left or it is too long.
    /// </summary>
    internal static string? SafeName(string? sent)
    {
        if (string.IsNullOrWhiteSpace(sent))
        {
            return null;
        }

        string last = sent[(sent.LastIndexOfAny(['/', '\\']) + 1)..];
        StringBuilder safe = new(last.Length);
        foreach (char c in last)
        {
            UnicodeCategory category = char.GetUnicodeCategory(c);
            bool hidden = category is UnicodeCategory.Control or UnicodeCategory.LineSeparator
                    or UnicodeCategory.ParagraphSeparator
                || (category == UnicodeCategory.Format && c != ZeroWidthNonJoiner);
            if (!hidden && "<>:\"|?*".IndexOf(c) < 0)
            {
                safe.Append(c);
            }
        }

        string name = safe.ToString().Trim().Trim('.').Trim();
        return name.Length is > 0 and <= MaximumNameLength ? name : null;
    }

    internal sealed record Kind(string MediaType, string[] Extensions, byte[] Signature)
    {
        internal bool Names(string fileName) =>
            Extensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

        internal bool Matches(ReadOnlySpan<byte> content) => content.StartsWith(Signature);
    }
}
