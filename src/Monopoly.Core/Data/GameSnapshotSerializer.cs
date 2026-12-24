using System.Text.Json;
using System.Text.Json.Serialization;
using Monopoly.Core.Model;

namespace Monopoly.Core.Data;

public static class GameSnapshotSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string ToJson(GameView view) => JsonSerializer.Serialize(view, Options);

    public static GameView FromJson(string json) =>
        JsonSerializer.Deserialize<GameView>(json, Options)
        ?? throw new InvalidOperationException("Failed to deserialize GameView snapshot.");
}
