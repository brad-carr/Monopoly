namespace Monopoly.Core.Model;

public readonly record struct AccountId(Guid Value)
{
    public static readonly AccountId Bank = new(Guid.Empty);
    public static readonly AccountId FreeParking = new(new Guid("00000000-0000-0000-0000-000000000001"));
    public static AccountId New() => new(Guid.NewGuid());
    public bool IsBank => Value == Guid.Empty;
    public bool IsFreeParking => Value == FreeParking.Value;
    public override string ToString() => IsBank ? "BANK" : IsFreeParking ? "FREE_PARKING" : Value.ToString("N")[..8];
}

public enum AccountType
{
    Player,
    Bank,
    FreeParking
}

public sealed record AccountSnapshot(
    AccountId Id,
    string Name,
    string Token,
    int Cash,
    int Position,
    bool InJail,
    int JailTurns,
    int GetOutOfJailFreeCards,
    bool IsBankrupt,
    IReadOnlyList<int> OwnedPositions,
    IReadOnlyList<Card>? OwnedCards = null,
    AccountType Type = AccountType.Player)
{
    public IReadOnlyList<Card> Cards => OwnedCards ?? [];
    public bool HoldsGetOutOfJailCard => Cards.Any(c => c.Effect == CardEffect.GetOutOfJailFree) || GetOutOfJailFreeCards > 0;
}

public sealed record PropertySnapshot(
    int Position,
    AccountId? OwnerId,
    int Houses,
    bool IsMortgaged);

public sealed record GameView(
    int TurnNumber,
    AccountId CurrentPlayerId,
    IReadOnlyList<Tile> Tiles,
    IReadOnlyList<AccountSnapshot> Players,
    IReadOnlyList<PropertySnapshot> Properties,
    int AvailableHouses,
    int AvailableHotels)
{
    public int FreeParkingPot => Players.FirstOrDefault(p => p.Type == AccountType.FreeParking)?.Cash ?? 0;
    public AccountSnapshot GetPlayer(AccountId id) => Players.First(p => p.Id == id);
    public PropertySnapshot GetProperty(int position) => Properties.First(p => p.Position == position);
}
