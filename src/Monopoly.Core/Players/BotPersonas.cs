using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;

namespace Monopoly.Core.Players;

public sealed class AlwaysBuyBot(string name, string token) : IPlayerPersona
{
    public string Name { get; } = name;
    public string Token { get; } = token;
    public string Description => "The Wildcard (Wallace) — buys everything with boundless optimism";
    public IReadOnlyList<string> VictoryCatchPhrases { get; } =
    [
        "Cracking win, Gromit!",
        "No cheese, just Mayfair!",
        "See? Buying everything works!"
    ];

    public Task<GameAction> ChooseActionAsync(
        GameView view,
        IReadOnlyList<GameAction> validActions,
        CancellationToken ct = default)
    {
        var acceptTrade = validActions.OfType<GameAction.AcceptTrade>().FirstOrDefault();
        var rejectTrade = validActions.OfType<GameAction.RejectTrade>().FirstOrDefault();
        if (acceptTrade is not null && rejectTrade is not null)
        {
            var accept = BotTradeEvaluator.IsFair(view, acceptTrade, minRatio: 0.9);
            return Task.FromResult<GameAction>(accept ? acceptTrade : rejectTrade);
        }

        var auctionPass = validActions.OfType<GameAction.PassAuction>().FirstOrDefault();
        if (auctionPass is not null)
        {
            var bid = validActions.OfType<GameAction.PlaceBid>().FirstOrDefault();
            if (bid is not null && bid.Amount <= view.Tiles[bid.Position].Price)
            {
                return Task.FromResult<GameAction>(bid);
            }
            return Task.FromResult<GameAction>(auctionPass);
        }

        var action = validActions.OfType<GameAction.BuyProperty>().FirstOrDefault()
            ?? validActions.OfType<GameAction.BuildHouse>().FirstOrDefault()
            ?? validActions.OfType<GameAction.UnmortgageProperty>().FirstOrDefault()
            ?? validActions.OfType<GameAction.UseGetOutOfJailFreeCard>().FirstOrDefault()
            ?? validActions.OfType<GameAction.EndTurnManagement>().FirstOrDefault()
            ?? validActions.OfType<GameAction.SellHouse>().FirstOrDefault()
            ?? validActions.OfType<GameAction.MortgageProperty>().FirstOrDefault()
            ?? validActions.First();

        return Task.FromResult(action);
    }
}

public sealed class CautiousBot(string name, string token, int minCashReserve = 300) : IPlayerPersona
{
    public string Name { get; } = name;
    public string Token { get; } = token;
    public string Description => $"The Hoarder (Sméagol) — guards a £{minCashReserve} hoard of gold";
    public IReadOnlyList<string> VictoryCatchPhrases { get; } =
    [
        "My precious! They tried to steal it from us!",
        "Sneaky little hobbitses! Wicked, tricksy, false—and now bankrupt!",
        "We keeps the pennies, yes we does!"
    ];

    public Task<GameAction> ChooseActionAsync(
        GameView view,
        IReadOnlyList<GameAction> validActions,
        CancellationToken ct = default)
    {
        var me = view.GetPlayer(view.CurrentPlayerId);
        var acceptTrade = validActions.OfType<GameAction.AcceptTrade>().FirstOrDefault();
        var rejectTrade = validActions.OfType<GameAction.RejectTrade>().FirstOrDefault();
        if (acceptTrade is not null && rejectTrade is not null)
        {
            var cashAfter = me.Cash + acceptTrade.OfferedCash - acceptTrade.RequestedCash;
            var accept = cashAfter >= minCashReserve && BotTradeEvaluator.IsFair(view, acceptTrade, minRatio: 1.2);
            return Task.FromResult<GameAction>(accept ? acceptTrade : rejectTrade);
        }

        var buy = validActions.OfType<GameAction.BuyProperty>().FirstOrDefault();
        if (buy is not null)
        {
            var price = view.Tiles[buy.Position].Price;
            if (me.Cash - price >= minCashReserve)
            {
                return Task.FromResult<GameAction>(buy);
            }

            var decline = validActions.OfType<GameAction.DeclineProperty>().FirstOrDefault();
            if (decline is not null)
            {
                return Task.FromResult<GameAction>(decline);
            }
        }

        var auctionPass = validActions.OfType<GameAction.PassAuction>().FirstOrDefault();
        if (auctionPass is not null)
        {
            var bid = validActions.OfType<GameAction.PlaceBid>().FirstOrDefault();
            if (bid is not null && bid.Amount <= (view.Tiles[bid.Position].Price * 0.75) && me.Cash - bid.Amount >= minCashReserve)
            {
                return Task.FromResult<GameAction>(bid);
            }
            return Task.FromResult<GameAction>(auctionPass);
        }

        var build = validActions.OfType<GameAction.BuildHouse>()
            .FirstOrDefault(b => me.Cash - view.Tiles[b.Position].HouseCost >= minCashReserve);
        if (build is not null)
        {
            return Task.FromResult<GameAction>(build);
        }

        var endMgmt = validActions.OfType<GameAction.EndTurnManagement>().FirstOrDefault();
        if (endMgmt is not null)
        {
            return Task.FromResult<GameAction>(endMgmt);
        }

        var sell = validActions.OfType<GameAction.SellHouse>().FirstOrDefault();
        if (sell is not null)
        {
            return Task.FromResult<GameAction>(sell);
        }

        var mortgage = validActions.OfType<GameAction.MortgageProperty>().FirstOrDefault();
        if (mortgage is not null)
        {
            return Task.FromResult<GameAction>(mortgage);
        }

        return Task.FromResult(validActions.First());
    }
}

internal static class BotTradeEvaluator
{
    /// <summary>
    /// Evaluates a trade proposal using face value (cash + tile prices):
    /// accepts when receivedValue >= givenValue * minRatio.
    /// </summary>
    public static bool IsFair(GameView view, GameAction.AcceptTrade trade, double minRatio)
    {
        var receivedValue = trade.OfferedCash + (trade.OfferedPositions?.Sum(p => view.Tiles[p].Price) ?? 0);
        var givenValue = trade.RequestedCash + (trade.RequestedPositions?.Sum(p => view.Tiles[p].Price) ?? 0);
        return givenValue <= 0 || receivedValue >= givenValue * minRatio;
    }
}
