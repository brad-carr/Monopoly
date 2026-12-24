using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Monopoly.Core.Model;

namespace Monopoly.Core.Data;

public static class UkEditionLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static Board LoadBoard() =>
        new(LoadResource<List<Tile>>("board.uk.json"));

    public static IReadOnlyList<Card> LoadChanceCards() =>
        LoadResource<List<Card>>("chance.uk.json");

    public static IReadOnlyList<Card> LoadCommunityChestCards() =>
        LoadResource<List<Card>>("community_chest.uk.json");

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
}
