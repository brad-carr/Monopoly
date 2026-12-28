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
    public sealed record PlaceBid(int Position, int Amount, int HighBid = 0, AccountId? HighBidderId = null) : GameAction;
    public sealed record PassAuction(int Position) : GameAction;
    public sealed record PayIncomeTaxFlat(int Amount) : GameAction;
    public sealed record PayIncomeTaxPercent(int Amount) : GameAction;
    public sealed record ProposeTrade(
        AccountId TargetPlayerId,
        int OfferedCash,
        int RequestedCash,
        IReadOnlyList<int> OfferedPositions,
        IReadOnlyList<int> RequestedPositions) : GameAction;
    public sealed record AcceptTrade(
        AccountId? FromPlayerId = null,
        int OfferedCash = 0,
        int RequestedCash = 0,
        IReadOnlyList<int>? OfferedPositions = null,
        IReadOnlyList<int>? RequestedPositions = null) : GameAction;
    public sealed record RejectTrade(
        AccountId? FromPlayerId = null,
        int OfferedCash = 0,
        int RequestedCash = 0,
        IReadOnlyList<int>? OfferedPositions = null,
        IReadOnlyList<int>? RequestedPositions = null) : GameAction;
    public sealed record EndTurnManagement : GameAction;
    public sealed record DeclareBankruptcy(int Shortfall = 0) : GameAction;
}

public abstract record GameEvent
{
    public sealed record GameStarted(IReadOnlyList<AccountSnapshot> Players) : GameEvent;
    public sealed record TurnStarted(int TurnNumber, AccountId AccountId) : GameEvent;
    public sealed record DiceRolled(AccountId AccountId, int Die1, int Die2, bool IsDouble) : GameEvent;
    public sealed record PlayerMoved(AccountId AccountId, int FromPosition, int ToPosition, bool PassedGo) : GameEvent;
    public sealed record PropertyPurchased(AccountId AccountId, int Position, string TileName, int Price) : GameEvent;
    public sealed record PropertyDeclined(AccountId AccountId, int Position, string TileName) : GameEvent;
    public sealed record RentPaid(AccountId FromPlayerId, AccountId ToPlayerId, int Position, string TileName, int Amount) : GameEvent;
    public sealed record TaxPaid(AccountId AccountId, int Position, string TileName, int Amount) : GameEvent;
    public sealed record CardDrawn(AccountId AccountId, DeckType Deck, string Text) : GameEvent;
    public sealed record SentToJail(AccountId AccountId) : GameEvent;
    public sealed record ReleasedFromJail(AccountId AccountId, string Reason) : GameEvent;
    public sealed record HouseBuilt(AccountId AccountId, int Position, string TileName, int NewHouseCount, int Cost) : GameEvent;
    public sealed record HouseSold(AccountId AccountId, int Position, string TileName, int NewHouseCount, int Refund) : GameEvent;
    public sealed record PropertyMortgaged(AccountId AccountId, int Position, string TileName, int AmountReceived) : GameEvent;
    public sealed record PropertyUnmortgaged(AccountId AccountId, int Position, string TileName, int Cost) : GameEvent;
    public sealed record AuctionStarted(int Position, string TileName) : GameEvent;
    public sealed record BidPlaced(AccountId AccountId, int Position, int Amount) : GameEvent;
    public sealed record AuctionWon(AccountId WinnerId, int Position, string TileName, int Amount) : GameEvent;
    public sealed record AuctionNoSale(int Position, string TileName) : GameEvent;
    public sealed record FreeParkingCollected(AccountId AccountId, int Amount) : GameEvent;
    public sealed record TradeAccepted(
        AccountId FromPlayerId,
        AccountId ToPlayerId,
        int OfferedCash = 0,
        int RequestedCash = 0,
        IReadOnlyList<int>? OfferedPositions = null,
        IReadOnlyList<int>? RequestedPositions = null) : GameEvent;
    public sealed record TradeRejected(
        AccountId FromPlayerId,
        AccountId ToPlayerId,
        int OfferedCash = 0,
        int RequestedCash = 0,
        IReadOnlyList<int>? OfferedPositions = null,
        IReadOnlyList<int>? RequestedPositions = null) : GameEvent;
    public sealed record PlayerBankrupt(AccountId AccountId, AccountId? CreditorId) : GameEvent;
    public sealed record GameEnded(AccountId WinnerId, int TotalTurns) : GameEvent;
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
