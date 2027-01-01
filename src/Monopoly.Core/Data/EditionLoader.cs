using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Monopoly.Core.Model;

namespace Monopoly.Core.Data;

/// <summary>
/// Lightweight summary of an available edition for selection UIs.
/// </summary>
public sealed record EditionSummary(
    string Code,
    string Name,
    string CurrencySymbol);

/// <summary>
/// Fully resolved edition data with all tile names, currency symbols, and card placeholders expanded.
/// </summary>
public sealed record EditionData(
    string Code,
    string Name,
    string CurrencySymbol,
    Board Board,
    IReadOnlyList<Card> ChanceCards,
    IReadOnlyList<Card> CommunityChestCards);

/// <summary>
/// Loads invariant board/card mechanics from <c>board.json</c> and applies an edition skin
/// from <c>edition.{code}.json</c>, resolving all placeholders up front.
/// </summary>
public static partial class EditionLoader
{
    public const string DefaultEdition = "uk";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static IReadOnlyList<EditionSummary> ListAvailableEditions()
    {
        var dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
        var searchDir = Directory.Exists(dataDir) ? dataDir : AppContext.BaseDirectory;
        var results = new List<EditionSummary>();
        foreach (var file in Directory.EnumerateFiles(searchDir, "edition.*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var json = File.ReadAllText(file);
            var skin = JsonSerializer.Deserialize<EditionSkin>(json, Options);
            if (skin is not null)
                results.Add(new EditionSummary(skin.Code, skin.Name, skin.CurrencySymbol));
        }
        return results;
    }

    public static string DetectDefaultEdition(RegionInfo? region = null)
    {
        try
        {
            var country = (region ?? RegionInfo.CurrentRegion).TwoLetterISORegionName;
            var candidate = country.ToUpperInvariant() switch
            {
                "US" => "us",
                "FR" => "fr",
                "DE" => "de",
                "LT" => "lt",
                "CH" => "ch",
                _ => DefaultEdition
            };
            var available = ListAvailableEditions();
            if (available.Any(e => e.Code.Equals(candidate, StringComparison.OrdinalIgnoreCase)))
                return candidate;
            return available.FirstOrDefault()?.Code ?? DefaultEdition;
        }
        catch
        {
            return DefaultEdition;
        }
    }

    public static EditionData Load(string edition = DefaultEdition)
    {
        var code = NormalizeEdition(edition);
        var template = LoadResource<BoardTemplate>("board.json");
        var skin = LoadResource<EditionSkin>($"edition.{code}.json");

        var tilePositionById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var resolvedTiles = new List<Tile>(template.Tiles.Count);

        foreach (var raw in template.Tiles)
        {
            if (!skin.TileNames.TryGetValue(raw.Id, out var displayName))
                throw new InvalidOperationException(
                    $"Edition '{code}' is missing a display name for tile '{raw.Id}'.");

            tilePositionById[raw.Id] = raw.Position;
            resolvedTiles.Add(new Tile(
                Position: raw.Position,
                Id: raw.Id,
                Name: displayName,
                Type: raw.Type,
                ColorGroup: raw.ColorGroup,
                Price: raw.Price,
                MortgageValue: raw.MortgageValue,
                HouseCost: raw.HouseCost,
                TaxAmount: raw.TaxAmount,
                Rent: raw.Rent));
        }

        var chance = ResolveCards(template.Chance, skin, tilePositionById);
        var chest = ResolveCards(template.CommunityChest, skin, tilePositionById);

        return new EditionData(
            Code: skin.Code,
            Name: skin.Name,
            CurrencySymbol: skin.CurrencySymbol,
            Board: new Board(resolvedTiles),
            ChanceCards: chance,
            CommunityChestCards: chest);
    }

    public static Board LoadBoard(string edition = DefaultEdition) =>
        Load(edition).Board;

    public static IReadOnlyList<Card> LoadChanceCards(string edition = DefaultEdition) =>
        Load(edition).ChanceCards;

    public static IReadOnlyList<Card> LoadCommunityChestCards(string edition = DefaultEdition) =>
        Load(edition).CommunityChestCards;

    private static IReadOnlyList<Card> ResolveCards(
        List<CardTemplate> templates,
        EditionSkin skin,
        Dictionary<string, int> tilePositionById)
    {
        var cards = new List<Card>(templates.Count);
        foreach (var raw in templates)
        {
            int targetPosition = raw.TargetPosition;
            if (!string.IsNullOrWhiteSpace(raw.TargetTileId))
            {
                if (!tilePositionById.TryGetValue(raw.TargetTileId, out var pos))
                    throw new InvalidOperationException(
                        $"Card '{raw.Id}' references unknown tile id '{raw.TargetTileId}'.");
                targetPosition = pos;
            }

            var templateText = skin.CardText is not null && skin.CardText.TryGetValue(raw.Id, out var overrideText)
                ? overrideText
                : raw.Text;

            var resolvedText = ResolvePlaceholders(templateText, skin);
            cards.Add(new Card(
                Id: raw.Id,
                Text: resolvedText,
                Effect: raw.Effect,
                TargetPosition: targetPosition,
                Amount: raw.Amount,
                PerHouse: raw.PerHouse,
                PerHotel: raw.PerHotel));
        }
        return cards;
    }

    private static string ResolvePlaceholders(string text, EditionSkin skin)
    {
        var withCurrency = text.Replace("{currency}", skin.CurrencySymbol, StringComparison.Ordinal);
        return TilePlaceholderRegex().Replace(withCurrency, match =>
        {
            var tileId = match.Groups[1].Value;
            if (!skin.TileNames.TryGetValue(tileId, out var tileName))
                throw new InvalidOperationException(
                    $"Edition '{skin.Code}' is missing a display name for placeholder '{{tile:{tileId}}}'.");
            return tileName;
        });
    }

    [GeneratedRegex(@"\{tile:([a-zA-Z0-9_]+)\}")]
    private static partial Regex TilePlaceholderRegex();

    private static string NormalizeEdition(string edition)
    {
        var normalized = edition?.Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(normalized) ? DefaultEdition : normalized;
    }

    private static T LoadResource<T>(string fileName)
    {
        var dataPath = Path.Combine(AppContext.BaseDirectory, "Data", fileName);
        var rootPath = Path.Combine(AppContext.BaseDirectory, fileName);
        var path = File.Exists(dataPath) ? dataPath : rootPath;
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"Edition data file '{fileName}' not found at '{dataPath}' or '{rootPath}'.", path);
        }

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<T>(json, Options)
            ?? throw new InvalidOperationException($"Failed to deserialize '{path}'.");
    }

    private sealed record BoardTemplate(
        List<TileTemplate> Tiles,
        List<CardTemplate> Chance,
        List<CardTemplate> CommunityChest);

    private sealed record TileTemplate(
        int Position,
        string Id,
        TileType Type,
        ColorGroup ColorGroup = ColorGroup.None,
        int Price = 0,
        int MortgageValue = 0,
        int HouseCost = 0,
        int[]? Rent = null,
        int TaxAmount = 0);

    private sealed record CardTemplate(
        string Id,
        string Text,
        CardEffect Effect,
        int Amount = 0,
        int TargetPosition = 0,
        string? TargetTileId = null,
        int PerHouse = 0,
        int PerHotel = 0);

    private sealed record EditionSkin(
        string Code,
        string Name,
        string CurrencySymbol,
        Dictionary<string, string> TileNames,
        Dictionary<string, string>? CardText = null);
}
