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

/// <summary>
/// Pure financial and asset holdings (no board presence).
/// Bank and FreeParking are Accounts without an attached Player.
/// </summary>
public sealed record Account(
    AccountId Id,
    AccountType Type,
    int Cash,
    IReadOnlyList<int> OwnedPositions,
    IReadOnlyList<Card> OwnedCards)
{
    public bool HoldsGetOutOfJailCard => OwnedCards.Any(c => c.Effect == CardEffect.GetOutOfJailFree);
}

/// <summary>
/// Board participant linked to an <see cref="Account"/> via <see cref="AccountId"/>.
/// </summary>
public sealed record Player(
    AccountId AccountId,
    string Name,
    string Token,
    int Position,
    bool InJail,
    int JailTurns,
    bool IsBankrupt);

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
    public IReadOnlyList<Account> Accounts => Players.Select(p => new Account(p.Id, p.Type, p.Cash, p.OwnedPositions, p.Cards)).ToArray();
    public IReadOnlyList<Player> ActiveParticipants => Players
        .Where(p => p.Type == AccountType.Player && !p.IsBankrupt)
        .Select(p => new Player(p.Id, p.Name, p.Token, p.Position, p.InJail, p.JailTurns, p.IsBankrupt))
        .ToArray();
    public Account GetAccount(AccountId id)
    {
        var p = GetPlayer(id);
        return new Account(p.Id, p.Type, p.Cash, p.OwnedPositions, p.Cards);
    }
    public AccountSnapshot GetPlayer(AccountId id) => Players.First(p => p.Id == id);
    public PropertySnapshot GetProperty(int position) => Properties.First(p => p.Position == position);

    public bool IsTradeable(int position)
    {
        var group = Tiles[position].ColorGroup;
        if (group == ColorGroup.None)
            return GetProperty(position).Houses == 0;
        return !Tiles.Where(t => t.ColorGroup == group).Any(t => GetProperty(t.Position).Houses > 0);
    }

    public int GetUnmortgageCost(int position) =>
        (int)Math.Ceiling(Tiles[position].MortgageValue * 1.1);

    public int GetHouseSellProceeds(int position) =>
        Tiles[position].HouseCost / 2;

    public int GetNetWorth(AccountSnapshot player) =>
        player.Cash + player.OwnedPositions.Sum(pos =>
        {
            var prop = GetProperty(pos);
            var tile = Tiles[pos];
            return (prop.IsMortgaged ? tile.MortgageValue : tile.Price) + (prop.Houses * tile.HouseCost);
        });

    public IReadOnlyList<ColorGroup> GetNewlyCompletedMonopolies(AccountSnapshot player, IReadOnlyList<int> addedPositions)
    {
        var result = new List<ColorGroup>();
        foreach (var group in addedPositions.Select(p => Tiles[p].ColorGroup).Where(g => g != ColorGroup.None).Distinct())
        {
            var groupPos = Tiles.Where(t => t.ColorGroup == group).Select(t => t.Position).ToList();
            if (groupPos.All(p => player.OwnedPositions.Contains(p) || addedPositions.Contains(p))
                && !groupPos.All(p => player.OwnedPositions.Contains(p)))
            {
                result.Add(group);
            }
        }
        return result;
    }
}
