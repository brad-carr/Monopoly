namespace Monopoly.Core.Model;

public enum TileType
{
    Go,
    Property,
    Station,
    Utility,
    Tax,
    Chance,
    CommunityChest,
    Jail,
    FreeParking,
    GoToJail
}

public enum ColorGroup
{
    None,
    Brown,
    LightBlue,
    Pink,
    Orange,
    Red,
    Yellow,
    Green,
    DarkBlue
}

public sealed record Tile(
    int Position,
    string Id,
    string Name,
    TileType Type,
    ColorGroup ColorGroup = ColorGroup.None,
    int Price = 0,
    int MortgageValue = 0,
    int HouseCost = 0,
    int TaxAmount = 0,
    int[]? Rent = null);

public sealed class Board
{
    public const int TileCount = 40;
    public const int GoPosition = 0;
    public const int JailPosition = 10;

    private readonly Tile[] _tiles;

    public Board(IEnumerable<Tile> tiles)
    {
        _tiles = tiles.OrderBy(t => t.Position).ToArray();
        if (_tiles.Length != TileCount)
        {
            throw new ArgumentException($"A Monopoly board must have exactly {TileCount} tiles.", nameof(tiles));
        }
    }

    public IReadOnlyList<Tile> Tiles => _tiles;

    public Tile GetTile(int position)
    {
        var normalized = ((position % TileCount) + TileCount) % TileCount;
        return _tiles[normalized];
    }

    public IReadOnlyList<Tile> GetColorGroup(ColorGroup group) =>
        _tiles.Where(t => t.ColorGroup == group).ToArray();
}
