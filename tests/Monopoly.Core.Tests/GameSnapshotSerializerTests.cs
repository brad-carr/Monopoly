using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public sealed class GameSnapshotSerializerTests
{
    [Fact]
    public void ToJson_And_FromJson_RoundTripsGameView()
    {
        var tiles = UkEditionLoader.LoadBoard().Tiles;
        var aliceId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(aliceId, "Alice", "Top Hat", 1250, 14, false, 0, 1, false, [1, 3], Type: AccountType.Player),
        };
        var props = tiles.Select(t => t.Position == 1
            ? new PropertySnapshot(t.Position, aliceId, 2, false)
            : new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var original = new GameView(12, aliceId, tiles, players, props, 30, 12);

        var json = GameSnapshotSerializer.ToJson(original);
        Assert.Contains("\"TurnNumber\": 12", json);

        var restored = GameSnapshotSerializer.FromJson(json);
        Assert.Equal(12, restored.TurnNumber);
        Assert.Equal(aliceId, restored.CurrentPlayerId);
        Assert.Equal(30, restored.AvailableHouses);
        Assert.Equal(12, restored.AvailableHotels);
        Assert.Equal("Alice", restored.GetPlayer(aliceId).Name);
        Assert.Equal(1250, restored.GetPlayer(aliceId).Cash);
        Assert.Equal(2, restored.Properties.First(p => p.Position == 1).Houses);
    }

    [Fact]
    public void FromJson_NullLiteral_ThrowsInvalidOperationException()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => GameSnapshotSerializer.FromJson("null"));
        Assert.Equal("Failed to deserialize GameView snapshot.", ex.Message);
    }
}
