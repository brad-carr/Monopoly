using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public sealed class GameEventLogUnitTests
{
    [Fact]
    public void SerializeLedger_SetsLedgerKindAndType()
    {
        var cmd = new LedgerCommand.TransferCash(AccountId.Bank, null, 200);
        var json = GameEventLog.SerializeLedger(7, cmd);
        var entry = GameEventLog.Deserialize(json);

        Assert.Equal(7, entry.Turn);
        Assert.Equal("ledger", entry.Kind);
        Assert.Equal(nameof(LedgerCommand.TransferCash), entry.Type);
        Assert.Equal(200, entry.Data.GetProperty("Amount").GetInt32());
    }

    [Fact]
    public void Deserialize_NullLiteral_ThrowsInvalidOperationException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => GameEventLog.Deserialize("null"));
        Assert.Equal("Failed to deserialize log entry: 'null'.", ex.Message);
    }

    [Fact]
    public void FileJsonlLogWriter_CreatesDirectoryTruncatesAndAppends()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"monopoly-log-{Guid.NewGuid():N}");
        var path = Path.Combine(tempDir, "nested", "game.jsonl");
        try
        {
            var entry1 = GameEventLog.Deserialize(
                GameEventLog.SerializeLedger(1, new LedgerCommand.TransferCash(AccountId.Bank, null, 100)));
            var entry2 = GameEventLog.Deserialize(
                GameEventLog.SerializeLedger(2, new LedgerCommand.TransferCash(AccountId.Bank, null, 50)));

            var writer = new FileJsonlLogWriter(path, truncate: true);
            Assert.True(File.Exists(path));
            writer.Write(entry1);
            Assert.Single(File.ReadAllLines(path));

            // truncate: false appends to existing content
            var appender = new FileJsonlLogWriter(path, truncate: false);
            appender.Write(entry2);
            var lines = File.ReadAllLines(path);
            Assert.Equal(2, lines.Length);
            Assert.Equal(1, GameEventLog.Deserialize(lines[0]).Turn);
            Assert.Equal(2, GameEventLog.Deserialize(lines[1]).Turn);

            // truncate: true clears existing content
            _ = new FileJsonlLogWriter(path, truncate: true);
            Assert.Empty(File.ReadAllLines(path));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
