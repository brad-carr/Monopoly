using System.Text.RegularExpressions;

namespace Monopoly.Core.Data;

/// <summary>
/// Resolves generic message placeholders (<c>{currency}</c>, <c>{tile:&lt;id&gt;}</c>,
/// <c>{player:&lt;id&gt;}</c>) in a single unified place for both core data and live server events.
/// </summary>
public static partial class MessageRenderer
{
    public static string Render(
        string template,
        string? currencySymbol = null,
        IReadOnlyDictionary<string, string>? tileNames = null,
        IReadOnlyDictionary<string, string>? playerNames = null)
    {
        if (string.IsNullOrEmpty(template) || !template.Contains('{'))
            return template;

        var result = currencySymbol is not null
            ? template.Replace("{currency}", currencySymbol, StringComparison.Ordinal)
            : template;

        if (tileNames is not null && result.Contains("{tile:", StringComparison.Ordinal))
        {
            result = TilePlaceholderRegex().Replace(result, match =>
                tileNames.TryGetValue(match.Groups[1].Value, out var name) ? name : match.Value);
        }

        if (playerNames is not null && result.Contains("{player:", StringComparison.Ordinal))
        {
            result = PlayerPlaceholderRegex().Replace(result, match =>
                playerNames.TryGetValue(match.Groups[1].Value, out var name) ? name : match.Value);
        }

        return result;
    }

    [GeneratedRegex(@"\{tile:([a-zA-Z0-9_]+)\}")]
    private static partial Regex TilePlaceholderRegex();

    [GeneratedRegex(@"\{player:([a-zA-Z0-9_-]+)\}")]
    private static partial Regex PlayerPlaceholderRegex();
}
