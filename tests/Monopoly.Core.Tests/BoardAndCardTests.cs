using Monopoly.Core.Data;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public sealed class BoardAndCardTests
{
    [Fact]
    public void Board_SortsTilesAndValidatesCount()
    {
        var tiles = UkEditionLoader.LoadBoard().Tiles.Reverse().ToList();
        var board = new Board(tiles);

        Assert.Equal(Board.TileCount, board.Tiles.Count);
        Assert.Equal(0, board.Tiles[0].Position);
        Assert.Equal(39, board.Tiles[39].Position);

        var tooFew = Assert.Throws<ArgumentException>(() => new Board(tiles.Take(39)));
        Assert.Contains("40", tooFew.Message);
        Assert.Throws<ArgumentException>(() => new Board(tiles.Append(tiles[0])));
    }

    [Fact]
    public void Board_GetTile_NormalizesPositiveAndNegativeWrap()
    {
        var board = UkEditionLoader.LoadBoard();
        Assert.Equal(39, board.GetTile(-1).Position);
        Assert.Equal(1, board.GetTile(41).Position);
        Assert.Equal(0, board.GetTile(40).Position);

        var darkBlue = board.GetColorGroup(ColorGroup.DarkBlue);
        Assert.Equal([37, 39], darkBlue.Select(t => t.Position).ToArray());
    }

    [Fact]
    public void Deck_StampsTypeShufflesAndHandlesJailCard()
    {
        var c1 = new Card("c1", "First", CardEffect.Receive, Amount: 10);
        var c2 = new Card("c2", "GOOJF", CardEffect.GetOutOfJailFree);
        var c3 = new Card("c3", "Third", CardEffect.Pay, Amount: 20);

        var unshuffled = new Deck(DeckType.CommunityChest, [c1, c2, c3]);
        Assert.Equal(DeckType.CommunityChest, unshuffled.Type);
        Assert.Equal(3, unshuffled.Count);

        var d1 = unshuffled.Draw();
        Assert.Equal("c1", d1.Id);
        Assert.Equal(DeckType.CommunityChest, d1.Deck);
        Assert.Equal(3, unshuffled.Count);

        var d2 = unshuffled.Draw();
        Assert.Equal("c2", d2.Id);
        Assert.Equal(2, unshuffled.Count);

        unshuffled.ReturnToBottom(d2);
        Assert.Equal(3, unshuffled.Count);
        Assert.Equal("c3", unshuffled.Draw().Id);
        Assert.Equal("c1", unshuffled.Draw().Id);
        Assert.Equal("c2", unshuffled.Draw().Id);

        var orderedIds = Enumerable.Range(0, 10).Select(i => new Card($"id{i}", $"T{i}", CardEffect.Receive)).ToList();
        var shuffled = new Deck(DeckType.Chance, orderedIds, new Random(42));
        var drawnIds = Enumerable.Range(0, 10).Select(_ => shuffled.Draw().Id).ToList();
        Assert.NotEqual(orderedIds.Select(c => c.Id), drawnIds);
    }

    [Fact]
    public void UkEditionLoader_LoadsBoardAndBothDecks()
    {
        var board = UkEditionLoader.LoadBoard();
        Assert.Equal(40, board.Tiles.Count);
        Assert.Equal("Mayfair", board.GetTile(39).Name);

        var chance = UkEditionLoader.LoadChanceCards();
        Assert.Equal(16, chance.Count);
        Assert.All(chance, c => Assert.False(string.IsNullOrWhiteSpace(c.Text)));

        var chest = UkEditionLoader.LoadCommunityChestCards();
        Assert.Equal(16, chest.Count);
        Assert.All(chest, c => Assert.False(string.IsNullOrWhiteSpace(c.Text)));
    }
}
