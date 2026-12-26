namespace Monopoly.Core.Model;

public readonly record struct PlayerId(Guid Value)
{
    public static readonly PlayerId Bank = new(Guid.Empty);
    public static PlayerId New() => new(Guid.NewGuid());
    public bool IsBank => Value == Guid.Empty;
    public override string ToString() => IsBank ? "BANK" : Value.ToString("N")[..8];
}

public sealed record PlayerSnapshot(
    PlayerId Id,
    string Name,
    string Token,
    int Cash,
    int Position,
    bool InJail,
    int JailTurns,
    int GetOutOfJailFreeCards,
    bool IsBankrupt,
    IReadOnlyList<int> OwnedPositions,
    IReadOnlyList<Card>? OwnedCards = null)
{
    public IReadOnlyList<Card> Cards => OwnedCards ?? [];
    public bool HoldsGetOutOfJailCard => Cards.Any(c => c.Effect == CardEffect.GetOutOfJailFree) || GetOutOfJailFreeCards > 0;
}

public sealed record PropertySnapshot(
    int Position,
    PlayerId? OwnerId,
    int Houses,
    bool IsMortgaged);

public sealed record GameView(
    int TurnNumber,
    PlayerId CurrentPlayerId,
    IReadOnlyList<Tile> Tiles,
    IReadOnlyList<PlayerSnapshot> Players,
    IReadOnlyList<PropertySnapshot> Properties,
    int AvailableHouses,
    int AvailableHotels,
    int FreeParkingPot = 0)
{
    public PlayerSnapshot GetPlayer(PlayerId id) => Players.First(p => p.Id == id);
    public PropertySnapshot GetProperty(int position) => Properties.First(p => p.Position == position);
}
