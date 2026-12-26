using Monopoly.Core.Model;

namespace Monopoly.Core.Abstractions;

public abstract record GameAction
{
    public sealed record BuyProperty(int Position) : GameAction;
    public sealed record DeclineProperty(int Position) : GameAction;
    public sealed record PayJailFine : GameAction;
    public sealed record UseGetOutOfJailFreeCard : GameAction;
    public sealed record RollForJailDouble : GameAction;
    public sealed record BuildHouse(int Position) : GameAction;
    public sealed record SellHouse(int Position) : GameAction;
    public sealed record MortgageProperty(int Position) : GameAction;
    public sealed record UnmortgageProperty(int Position) : GameAction;
    public sealed record PlaceBid(int Position, int Amount) : GameAction;
    public sealed record PassAuction(int Position) : GameAction;
    public sealed record PayIncomeTaxFlat(int Amount) : GameAction;
    public sealed record PayIncomeTaxPercent(int Amount) : GameAction;
    public sealed record ProposeTrade(
        PlayerId TargetPlayerId,
        int OfferedCash,
        int RequestedCash,
        IReadOnlyList<int> OfferedPositions,
        IReadOnlyList<int> RequestedPositions) : GameAction;
    public sealed record AcceptTrade(
        PlayerId? FromPlayerId = null,
        int OfferedCash = 0,
        int RequestedCash = 0,
        IReadOnlyList<int>? OfferedPositions = null,
        IReadOnlyList<int>? RequestedPositions = null) : GameAction;
    public sealed record RejectTrade(
        PlayerId? FromPlayerId = null,
        int OfferedCash = 0,
        int RequestedCash = 0,
        IReadOnlyList<int>? OfferedPositions = null,
        IReadOnlyList<int>? RequestedPositions = null) : GameAction;
    public sealed record EndTurnManagement : GameAction;
    public sealed record DeclareBankruptcy : GameAction;
}

public abstract record GameEvent
{
    public sealed record GameStarted(IReadOnlyList<PlayerSnapshot> Players) : GameEvent;
    public sealed record TurnStarted(int TurnNumber, PlayerId PlayerId) : GameEvent;
    public sealed record DiceRolled(PlayerId PlayerId, int Die1, int Die2, bool IsDouble) : GameEvent;
    public sealed record PlayerMoved(PlayerId PlayerId, int FromPosition, int ToPosition, bool PassedGo) : GameEvent;
    public sealed record PropertyPurchased(PlayerId PlayerId, int Position, string TileName, int Price) : GameEvent;
    public sealed record PropertyDeclined(PlayerId PlayerId, int Position, string TileName) : GameEvent;
    public sealed record RentPaid(PlayerId FromPlayerId, PlayerId ToPlayerId, int Position, string TileName, int Amount) : GameEvent;
    public sealed record TaxPaid(PlayerId PlayerId, int Position, string TileName, int Amount) : GameEvent;
    public sealed record CardDrawn(PlayerId PlayerId, DeckType Deck, string Text) : GameEvent;
    public sealed record SentToJail(PlayerId PlayerId) : GameEvent;
    public sealed record ReleasedFromJail(PlayerId PlayerId, string Reason) : GameEvent;
    public sealed record HouseBuilt(PlayerId PlayerId, int Position, string TileName, int NewHouseCount, int Cost) : GameEvent;
    public sealed record HouseSold(PlayerId PlayerId, int Position, string TileName, int NewHouseCount, int Refund) : GameEvent;
    public sealed record PropertyMortgaged(PlayerId PlayerId, int Position, string TileName, int AmountReceived) : GameEvent;
    public sealed record PropertyUnmortgaged(PlayerId PlayerId, int Position, string TileName, int Cost) : GameEvent;
    public sealed record AuctionStarted(int Position, string TileName) : GameEvent;
    public sealed record BidPlaced(PlayerId PlayerId, int Position, int Amount) : GameEvent;
    public sealed record AuctionWon(PlayerId WinnerId, int Position, string TileName, int Amount) : GameEvent;
    public sealed record AuctionNoSale(int Position, string TileName) : GameEvent;
    public sealed record FreeParkingCollected(PlayerId PlayerId, int Amount) : GameEvent;
    public sealed record TradeAccepted(
        PlayerId FromPlayerId,
        PlayerId ToPlayerId,
        int OfferedCash = 0,
        int RequestedCash = 0,
        IReadOnlyList<int>? OfferedPositions = null,
        IReadOnlyList<int>? RequestedPositions = null) : GameEvent;
    public sealed record TradeRejected(
        PlayerId FromPlayerId,
        PlayerId ToPlayerId,
        int OfferedCash = 0,
        int RequestedCash = 0,
        IReadOnlyList<int>? OfferedPositions = null,
        IReadOnlyList<int>? RequestedPositions = null) : GameEvent;
    public sealed record PlayerBankrupt(PlayerId PlayerId, PlayerId? CreditorId) : GameEvent;
    public sealed record GameEnded(PlayerId WinnerId, int TotalTurns) : GameEvent;
}

public interface IPlayerPersona
{
    string Name { get; }
    string Token { get; }
    string Description => "Player";
    IReadOnlyList<string> VictoryCatchPhrases => [];

    Task<GameAction> ChooseActionAsync(
        GameView view,
        IReadOnlyList<GameAction> validActions,
        CancellationToken ct = default);
}

public interface IGameRenderer
{
    Task OnEventAsync(GameEvent gameEvent, GameView view, CancellationToken ct = default);
}

public sealed class NoOpRenderer : IGameRenderer
{
    public static readonly NoOpRenderer Instance = new();
    public Task OnEventAsync(GameEvent gameEvent, GameView view, CancellationToken ct = default) =>
        Task.CompletedTask;
}

public readonly record struct DiceRoll(int Die1, int Die2)
{
    public int Total => Die1 + Die2;
    public bool IsDouble => Die1 == Die2;
}

public interface IDiceRoller
{
    DiceRoll Roll();
}

public sealed class RandomDiceRoller(Random? random = null) : IDiceRoller
{
    private readonly Random _random = random ?? Random.Shared;

    public DiceRoll Roll() => new(_random.Next(1, 7), _random.Next(1, 7));
}
