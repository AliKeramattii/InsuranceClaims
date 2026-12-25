using System.Globalization;
using System.Text.Json;
using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Admin;

public sealed record AdminField(string Key, string Label, string Kind = "text", int MaxLength = 200,
    bool Required = true, string? Initial = null, IReadOnlyDictionary<string, string>? Choices = null)
{
    internal object? Parse(string? value)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            if (!Required) return null;
            throw new FormatException();
        }

        return Kind switch
        {
            "id" when Guid.TryParse(value, out Guid id) && id != Guid.Empty => id,
            "fixed-id" when value == Initial && Guid.TryParse(value, out Guid fixedId) && fixedId != Guid.Empty => fixedId,
            "date" when DateTime.TryParseExact(value, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime date) => new DateTimeOffset(date, TimeSpan.Zero),
            "bool" when bool.TryParse(value, out bool flag) => flag,
            "flag" when Choices?.ContainsKey(value) == true => value switch
            {
                "on" => true,
                "off" => false,
                _ => null,
            },
            "choice" when Choices?.ContainsKey(value) == true => value,
            "text" when value.Length <= MaxLength && !value.Any(char.IsControl) => value,
            _ => throw new FormatException(),
        };
    }
}

public sealed record AdminCommand(string Label, string Path, HttpMethod Method, string Version,
    FreshAction? FreshAction, IReadOnlyList<AdminField> Fields, string? Redirect = null);

public sealed record AdminLink(string Label, string Path);
public sealed record AdminColumn(string Key, string Label);

public sealed record AdminScreen(string Title, string Path, AdminColumn[] Columns, string Cursor = "page",
    string Next = "nextPage", string Items = "items")
{
    /// <summary>One line under the title.</summary>
    internal string? Lead { get; init; }
    internal bool Single { get; init; }
    /// <summary>The lists this screen stands beside.</summary>
    internal AdminLink[] Tabs { get; init; } = [];
    internal AdminLink[] Links { get; init; } = [];
    internal Func<JsonElement, AdminLink[]>? RowLinks { get; init; }
    internal Func<JsonElement, JsonElement, string?, AdminCommand[]>? Commands { get; init; }
    internal Func<JsonElement, string?, AdminCommand[]>? HeaderCommands { get; init; }
}

internal static class AdminValues
{
    internal static JsonElement At(this JsonElement value, string property)
    {
        foreach (string segment in property.Split('.'))
        {
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(segment, out value)) return default;
        }
        return value;
    }

    internal static string? Text(this JsonElement item, string name) =>
        item.At(name) is { ValueKind: JsonValueKind.String } field ? field.GetString() : null;

    internal static Guid? Id(this JsonElement item, string name) =>
        Guid.TryParse(item.Text(name), out Guid id) && id != Guid.Empty ? id : null;

    internal static bool Flag(this JsonElement item, string name) => item.At(name).ValueKind == JsonValueKind.True;

    internal static int? Number(this JsonElement item, string name) =>
        item.At(name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out int number) ? number : null;
}
