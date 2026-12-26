using System.Text.Json;
using System.Text.Json.Serialization;

namespace Monopoly.Core.Data;

public sealed record GameLogEntry(
    int Turn,
    string Kind,      // "event" (mediator) or "ledger" (atomic GameLedger command)
    string Type,
    JsonElement Data);

public interface IGameLogWriter
{
    void Write(GameLogEntry entry);
}

public interface IGameLogReader
{
    IReadOnlyList<GameLogEntry> ReadAll();
}

public sealed class InMemoryGameLog : IGameLogWriter, IGameLogReader
{
    private readonly List<GameLogEntry> _entries = [];

    public void Write(GameLogEntry entry) => _entries.Add(entry);

    public IReadOnlyList<GameLogEntry> ReadAll() => _entries.AsReadOnly();
}

public sealed class FileJsonlLogWriter : IGameLogWriter
{
    private readonly string _path;

    public FileJsonlLogWriter(string path, bool truncate = true)
    {
        _path = path;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        if (truncate)
            File.WriteAllText(_path, string.Empty);
    }

    public void Write(GameLogEntry entry)
    {
        var line = System.Text.Json.JsonSerializer.Serialize(entry);
        File.AppendAllText(_path, line + Environment.NewLine);
    }
}

public static class GameEventLog
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static string SerializeEvent<T>(int turn, T gameEvent) where T : notnull =>
        Serialize(turn, "event", gameEvent.GetType().Name, gameEvent);

    public static string SerializeLedger<T>(int turn, T ledgerCommand) where T : notnull =>
        Serialize(turn, "ledger", ledgerCommand.GetType().Name, ledgerCommand);

    public static GameLogEntry Deserialize(string line) =>
        JsonSerializer.Deserialize<GameLogEntry>(line, Options)
        ?? throw new InvalidOperationException($"Failed to deserialize log entry: '{line}'.");

    private static string Serialize<T>(int turn, string kind, string type, T payload)
    {
        var element = JsonSerializer.SerializeToElement(payload, payload!.GetType(), Options);
        return JsonSerializer.Serialize(new GameLogEntry(turn, kind, type, element), Options);
    }
}
