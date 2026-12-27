using System.Text.Json;
using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;

namespace Monopoly.Core.Players;

public sealed record SmartBotWeights(
    double MinCashReserve = 200,
    double BuyValueMultiplier = 1.0,
    double CompleteMonopolyBonus = 1.8,
    double BlockMonopolyBonus = 1.5,
    double MaxAuctionBidRatio = 1.1,
    double BuildCashBuffer = 150,
    double JailExitCashThreshold = 600,
    double TradeFairnessRatio = 1.10,
    double TradeCashFlexibility = 0.50,
    double TradeMonopolyMultiplier = 2.20,
    double RiskAppetite = 0.15)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static SmartBotWeights FromJson(string json) =>
        JsonSerializer.Deserialize<SmartBotWeights>(json, JsonOptions)
        ?? throw new InvalidOperationException("Failed to deserialize SmartBotWeights.");

    public SmartBotWeights Mutate(Random rng, double strength = 0.25)
    {
        double Jitter(double value, double min, double max) =>
            Math.Clamp(value * (1.0 + ((rng.NextDouble() * 2.0 - 1.0) * strength)), min, max);

        return new SmartBotWeights(
            MinCashReserve: Jitter(MinCashReserve, 0, 800),
            BuyValueMultiplier: Jitter(BuyValueMultiplier, 0.3, 2.5),
            CompleteMonopolyBonus: Jitter(CompleteMonopolyBonus, 1.0, 4.0),
            BlockMonopolyBonus: Jitter(BlockMonopolyBonus, 1.0, 3.5),
            MaxAuctionBidRatio: Jitter(MaxAuctionBidRatio, 0.5, 2.5),
            BuildCashBuffer: Jitter(BuildCashBuffer, 0, 700),
            JailExitCashThreshold: Jitter(JailExitCashThreshold, 100, 1500),
            TradeFairnessRatio: Jitter(TradeFairnessRatio, 0.7, 2.0),
            TradeCashFlexibility: Jitter(TradeCashFlexibility, 0.1, 1.5),
            TradeMonopolyMultiplier: Jitter(TradeMonopolyMultiplier, 1.0, 4.0),
            RiskAppetite: Jitter(RiskAppetite, 0.0, 0.6));
    }
}

public sealed class SmartBot(
    string name,
    string token,
    SmartBotWeights? weights = null,
    string? description = null,
    IReadOnlyList<string>? victoryCatchPhrases = null) : IPlayerPersona
{
    private readonly Dictionary<(AccountId TargetId, int Position), int> _tradeAttempts = [];
    private int _lastTurnNumber;
    private const int MaxTradeAttempts = 3;

    public string Name { get; } = name;
    public string Token { get; } = token;
    public string Description { get; } = description ?? "SmartBot — adaptive evolutionary strategist";
    public IReadOnlyList<string> VictoryCatchPhrases { get; } = victoryCatchPhrases ??
    [
        "Strictly business.",
        "The numbers never lie.",
        "Checkmate on Mayfair."
    ];
    public SmartBotWeights Weights { get; } = weights ?? new SmartBotWeights();

    public Task<GameAction> ChooseActionAsync(
        GameView view,
        IReadOnlyList<GameAction> validActions,
        CancellationToken ct = default)
    {
        if (view.TurnNumber < _lastTurnNumber)
        {
            _tradeAttempts.Clear();
        }
        _lastTurnNumber = view.TurnNumber;

        var me = view.GetPlayer(view.CurrentPlayerId);

        // 0. Trade evaluation (accept/reject using actual offer value vs. requested value)
        var acceptTrade = validActions.OfType<GameAction.AcceptTrade>().FirstOrDefault();
        var rejectTrade = validActions.OfType<GameAction.RejectTrade>().FirstOrDefault();
        if (acceptTrade is not null && rejectTrade is not null)
        {
            var receivedValue = acceptTrade.OfferedCash * Weights.TradeCashFlexibility;
            if (acceptTrade.OfferedPositions is { Count: > 0 })
            {
                receivedValue += acceptTrade.OfferedPositions.Sum(pos =>
                {
                    var tile = view.Tiles[pos];
                    return tile.Price * EvaluateStrategicFactor(view, me, tile);
                });
            }

            var givenValue = (double)acceptTrade.RequestedCash;
            if (acceptTrade.RequestedPositions is { Count: > 0 })
            {
                var proposer = acceptTrade.FromPlayerId is AccountId fid
                    ? view.Players.FirstOrDefault(p => p.Id == fid)
                    : null;

                // Never hand a monopoly to a wealthier/stronger opponent for cash alone
                if (proposer is not null)
                {
                    var givesProposerMonopoly = acceptTrade.RequestedPositions.Any(pos =>
                        EvaluateStrategicFactor(view, proposer, view.Tiles[pos]) >= Weights.CompleteMonopolyBonus);
                    var gainsMyOwnMonopoly = acceptTrade.OfferedPositions is { Count: > 0 } &&
                        acceptTrade.OfferedPositions.Any(pos =>
                            EvaluateStrategicFactor(view, me, view.Tiles[pos]) >= Weights.CompleteMonopolyBonus);
                    var proposerIsAhead = proposer.Cash >= me.Cash || proposer.OwnedPositions.Count >= me.OwnedPositions.Count;

                    var netCashOffered = acceptTrade.OfferedCash - acceptTrade.RequestedCash;
                    var isSurvivalLifeline = IsSurvivalLifeline(view, me, proposer, netCashOffered);

                    if (givesProposerMonopoly && !gainsMyOwnMonopoly && proposerIsAhead && !isSurvivalLifeline)
                    {
                        return Task.FromResult<GameAction>(rejectTrade);
                    }
                }

                givenValue += acceptTrade.RequestedPositions.Sum(pos =>
                {
                    var tile = view.Tiles[pos];
                    var factor = proposer is not null
                        ? EvaluateStrategicFactor(view, proposer, tile) * Weights.TradeMonopolyMultiplier
                        : 1.0;
                    return tile.Price * Math.Max(1.0, factor);
                });
            }

            var accept = givenValue <= 0 || (receivedValue / givenValue) >= Math.Max(0.4, Weights.TradeFairnessRatio - Weights.RiskAppetite);
            return Task.FromResult<GameAction>(accept ? acceptTrade : rejectTrade);
        }

        // 1. Auction bidding
        var pass = validActions.OfType<GameAction.PassAuction>().FirstOrDefault();
        if (pass is not null)
        {
            var bid = validActions.OfType<GameAction.PlaceBid>().FirstOrDefault();
            if (bid is not null)
            {
                var tile = view.Tiles[bid.Position];
                var valueFactor = EvaluateStrategicFactor(view, me, tile);
                var maxBid = tile.Price * Weights.MaxAuctionBidRatio * valueFactor;
                if (bid.Amount <= maxBid && me.Cash - bid.Amount >= Weights.MinCashReserve * 0.5)
                {
                    return Task.FromResult<GameAction>(bid);
                }
            }
            return Task.FromResult<GameAction>(pass);
        }

        // 2. Buying unowned property
        var buy = validActions.OfType<GameAction.BuyProperty>().FirstOrDefault();
        if (buy is not null)
        {
            var tile = view.Tiles[buy.Position];
            var valueFactor = EvaluateStrategicFactor(view, me, tile) * Weights.BuyValueMultiplier;
            var keepReserve = valueFactor >= 1.4 ? Weights.MinCashReserve * 0.25 : Weights.MinCashReserve;
            if (me.Cash - tile.Price >= keepReserve)
            {
                return Task.FromResult<GameAction>(buy);
            }

            var decline = validActions.OfType<GameAction.DeclineProperty>().FirstOrDefault();
            if (decline is not null)
            {
                return Task.FromResult<GameAction>(decline);
            }
        }

        // 3. Income tax choice (if classic 10% enabled)
        var taxFlat = validActions.OfType<GameAction.PayIncomeTaxFlat>().FirstOrDefault();
        var taxPct = validActions.OfType<GameAction.PayIncomeTaxPercent>().FirstOrDefault();
        if (taxFlat is not null && taxPct is not null)
        {
            return Task.FromResult<GameAction>(taxPct.Amount < taxFlat.Amount ? taxPct : taxFlat);
        }

        // 4. Jail decisions
        var useCard = validActions.OfType<GameAction.UseGetOutOfJailFreeCard>().FirstOrDefault();
        if (useCard is not null)
        {
            return Task.FromResult<GameAction>(useCard);
        }

        var payJail = validActions.OfType<GameAction.PayJailFine>().FirstOrDefault();
        if (payJail is not null && me.Cash >= Weights.JailExitCashThreshold)
        {
            return Task.FromResult<GameAction>(payJail);
        }

        var rollJail = validActions.OfType<GameAction.RollForJailDouble>().FirstOrDefault();
        if (rollJail is not null)
        {
            return Task.FromResult<GameAction>(rollJail);
        }

        // 5. Turn management (build houses / unmortgage)
        var endMgmt = validActions.OfType<GameAction.EndTurnManagement>().FirstOrDefault();
        if (endMgmt is not null)
        {
            var build = validActions.OfType<GameAction.BuildHouse>()
                .OrderByDescending(b => view.Tiles[b.Position].Price)
                .FirstOrDefault(b => me.Cash - view.Tiles[b.Position].HouseCost >= Weights.BuildCashBuffer);
            if (build is not null)
            {
                return Task.FromResult<GameAction>(build);
            }

            var unmortgage = validActions.OfType<GameAction.UnmortgageProperty>()
                .FirstOrDefault(u =>
                    me.Cash - (int)Math.Ceiling(view.Tiles[u.Position].MortgageValue * 1.1) >= Weights.BuildCashBuffer * 1.2);
            if (unmortgage is not null)
            {
                return Task.FromResult<GameAction>(unmortgage);
            }

            var trade = TryBuildMonopolyTrade(view, me);
            if (trade is not null)
            {
                return Task.FromResult<GameAction>(trade);
            }

            var fireSale = TryBuildFireSaleTrade(view, me);
            if (fireSale is not null)
            {
                return Task.FromResult<GameAction>(fireSale);
            }

            return Task.FromResult<GameAction>(endMgmt);
        }

        // 6. Debt liquidation (mortgage singles first, then sell houses)
        var mortgage = validActions.OfType<GameAction.MortgageProperty>()
            .OrderBy(m => EvaluateStrategicFactor(view, me, view.Tiles[m.Position]))
            .FirstOrDefault();
        if (mortgage is not null)
        {
            return Task.FromResult<GameAction>(mortgage);
        }

        var sell = validActions.OfType<GameAction.SellHouse>().FirstOrDefault();
        if (sell is not null)
        {
            return Task.FromResult<GameAction>(sell);
        }

        return Task.FromResult(validActions.First());
    }

    public static double EstimateLongTermValue(GameView view, AccountSnapshot player, Tile tile, int lookaheadTurns = 20)
    {
        if (tile.Rent is null || tile.Rent.Length == 0)
        {
            return tile.Price;
        }

        var activeOpponents = Math.Max(1, view.Players.Count(p => !p.IsBankrupt && !p.Id.IsBank && p.Id != player.Id));
        var trafficMultiplier = tile.ColorGroup is ColorGroup.Orange or ColorGroup.Red ? 1.25 : 1.0;
        var expectedLandings = activeOpponents * lookaheadTurns * (trafficMultiplier / Board.TileCount);

        var completesMonopoly = false;
        if (tile.ColorGroup != ColorGroup.None)
        {
            var others = view.Tiles.Where(t => t.ColorGroup == tile.ColorGroup && t.Position != tile.Position).ToList();
            completesMonopoly = others.All(t => view.GetProperty(t.Position).OwnerId == player.Id);
        }

        if (completesMonopoly && tile.Rent.Length > 3)
        {
            // Classic Monopoly ROI sweet spot: 3 houses minus amortized build cost
            return (expectedLandings * tile.Rent[3]) - (tile.HouseCost * 1.5);
        }

        return tile.Price + (expectedLandings * tile.Rent[0]);
    }

    private double EvaluateStrategicFactor(GameView view, AccountSnapshot me, Tile tile)
    {
        if (tile.ColorGroup == ColorGroup.None)
        {
            return 1.0;
        }

        var group = view.Tiles.Where(t => t.ColorGroup == tile.ColorGroup).ToList();
        var others = group.Where(t => t.Position != tile.Position).ToList();
        var ownedByMe = others.Count(t => view.GetProperty(t.Position).OwnerId == me.Id);
        var ownedBySameOpponent = others
            .Select(t => view.GetProperty(t.Position).OwnerId)
            .Where(id => id is not null && id != me.Id)
            .GroupBy(id => id)
            .Select(g => g.Count())
            .DefaultIfEmpty(0)
            .Max();

        var factor = 1.0;
        if (ownedByMe == others.Count)
        {
            factor *= Weights.CompleteMonopolyBonus;
        }
        else if (ownedBySameOpponent == others.Count)
        {
            factor *= Weights.BlockMonopolyBonus;
        }

        return factor;
    }

    private GameAction.ProposeTrade? TryBuildMonopolyTrade(GameView view, AccountSnapshot me)
    {
        var colorGroups = view.Tiles
            .Where(t => t.ColorGroup != ColorGroup.None)
            .GroupBy(t => t.ColorGroup);

        foreach (var group in colorGroups)
        {
            var tiles = group.ToList();
            var missing = tiles.Where(t => view.GetProperty(t.Position).OwnerId != me.Id).ToList();
            if (missing.Count != 1)
                continue;

            var targetTile = missing[0];
            var targetProp = view.GetProperty(targetTile.Position);
            if (targetProp.OwnerId is not AccountId ownerId || ownerId == me.Id || targetProp.Houses > 0)
                continue;

            var key = (ownerId, targetTile.Position);
            var attempts = _tradeAttempts.GetValueOrDefault(key, 0);
            if (attempts >= MaxTradeAttempts)
                continue;

            var maxOffer = (int)Math.Min(
                me.Cash - Weights.MinCashReserve,
                targetTile.Price * Weights.TradeMonopolyMultiplier * 0.9);

            if (maxOffer < targetTile.Price)
                continue;

            // Progressive negotiation: start conservative (70%), escalate on later attempts (85%, 100%)
            var stretchRatio = attempts switch
            {
                0 => 0.70,
                1 => 0.85,
                _ => 1.00
            };
            var offerCash = Math.Max(targetTile.Price, (int)(maxOffer * stretchRatio));

            // On follow-up offers, look for a spare unimproved property the opponent needs as a sweetener
            var offeredPositions = new List<int>();
            if (attempts >= 1)
            {
                var opponent = view.Players.FirstOrDefault(p => p.Id == ownerId);
                if (opponent is not null)
                {
                    var sweetener = me.OwnedPositions
                        .Where(pos =>
                        {
                            var group = view.Tiles[pos].ColorGroup;
                            var hasBuildingsInGroup = group != ColorGroup.None
                                ? view.Tiles.Where(t => t.ColorGroup == group).Any(t => view.GetProperty(t.Position).Houses > 0)
                                : view.GetProperty(pos).Houses > 0;
                            return !hasBuildingsInGroup && group != targetTile.ColorGroup;
                        })
                        .Select(pos => view.Tiles[pos])
                        .Where(t => t.Price <= targetTile.Price * 1.5 &&
                                    EvaluateStrategicFactor(view, me, t) < Weights.CompleteMonopolyBonus &&
                                    EvaluateStrategicFactor(view, opponent, t) > 1.0)
                        .OrderBy(t => t.Price)
                        .FirstOrDefault();
                    if (sweetener is not null)
                    {
                        offeredPositions.Add(sweetener.Position);
                        offerCash = Math.Max(0, offerCash - sweetener.Price);
                    }
                }
            }

            _tradeAttempts[key] = attempts + 1;
            return new GameAction.ProposeTrade(
                ownerId,
                OfferedCash: offerCash,
                RequestedCash: 0,
                OfferedPositions: offeredPositions,
                RequestedPositions: [targetTile.Position]);
        }

        return null;
    }

    private static bool IsSurvivalLifeline(GameView view, AccountSnapshot me, AccountSnapshot proposer, int netCashOffered)
    {
        if (netCashOffered <= 0)
            return false;

        var proposerRents = proposer.OwnedPositions
            .Select(view.GetProperty)
            .Where(p => !p.IsMortgaged)
            .Select(p =>
            {
                var tile = view.Tiles[p.Position];
                return tile.Rent is { Length: > 0 } rent
                    ? (p.Houses < rent.Length ? rent[p.Houses] : rent[0])
                    : 0;
            })
            .Where(r => r > 0)
            .ToArray();

        if (proposerRents.Length == 0)
            return false;

        var avgThreat = proposerRents.Average();
        var maxThreat = proposerRents.Max();

        // Cash-strapped relative to the proposer's actual board rents, and the offer buys >= 2 extra hits of survival.
        return me.Cash < Math.Max(maxThreat, avgThreat * 2) && netCashOffered >= avgThreat * 2;
    }

    private GameAction.ProposeTrade? TryBuildFireSaleTrade(GameView view, AccountSnapshot me)
    {
        var opponents = view.ActiveParticipants
            .Where(p => p.AccountId != me.Id)
            .Select(p => view.GetPlayer(p.AccountId))
            .ToArray();
        if (opponents.Length == 0 || me.OwnedPositions.Count == 0)
            return null;

        var opponentThreats = opponents
            .Select(opp =>
            {
                var rents = opp.OwnedPositions
                    .Select(view.GetProperty)
                    .Where(p => !p.IsMortgaged)
                    .Select(p =>
                    {
                        var tile = view.Tiles[p.Position];
                        return tile.Rent is { Length: > 0 } r ? (p.Houses < r.Length ? r[p.Houses] : r[0]) : 0;
                    })
                    .Where(r => r > 0)
                    .ToArray();
                return (Opponent: opp, AvgRent: rents.Length > 0 ? rents.Average() : 0.0, MaxRent: rents.Length > 0 ? rents.Max() : 0);
            })
            .ToArray();

        var maxBoardThreat = opponentThreats.Max(x => x.MaxRent);
        var avgBoardThreat = opponentThreats.Where(x => x.AvgRent > 0).Select(x => x.AvgRent).DefaultIfEmpty(0).Average();
        if (maxBoardThreat == 0 || me.Cash >= maxBoardThreat)
            return null;

        // Only offer spare unimproved properties whose color group has no buildings
        var spareTiles = me.OwnedPositions
            .Where(pos =>
            {
                var group = view.Tiles[pos].ColorGroup;
                return group != ColorGroup.None
                    ? !view.Tiles.Where(t => t.ColorGroup == group).Any(t => view.GetProperty(t.Position).Houses > 0)
                    : view.GetProperty(pos).Houses == 0;
            })
            .Select(pos => view.Tiles[pos])
            .Where(t => EvaluateStrategicFactor(view, me, t) < Weights.CompleteMonopolyBonus)
            .OrderBy(t => t.Price)
            .ToArray();

        foreach (var tile in spareTiles)
        {
            // Prefer an opponent who would complete a monopoly with this tile; otherwise pick the largest threat
            var eligibleTargets = opponents
                .OrderByDescending(opp => EvaluateStrategicFactor(view, opp, tile) >= Weights.CompleteMonopolyBonus)
                .ThenByDescending(opp => opponentThreats.First(x => x.Opponent.Id == opp.Id).MaxRent)
                .ThenByDescending(opp => opp.Cash)
                .Where(opp =>
                {
                    var key = (opp.Id, tile.Position);
                    _tradeAttempts.TryGetValue(key, out var attempts);
                    return attempts < MaxTradeAttempts && opp.Cash >= tile.Price;
                })
                .ToArray();

            if (eligibleTargets.Length == 0)
                continue;

            // After a rejection, randomly shop the property to the next eligible buyer instead of always discounting
            var target = eligibleTargets.Length > 1
                && _tradeAttempts.TryGetValue((eligibleTargets[0].Id, tile.Position), out var topAttempts)
                && topAttempts > 0
                && Random.Shared.NextDouble() < 0.5
                    ? eligibleTargets[1]
                    : eligibleTargets[0];

            var key = (target.Id, tile.Position);
            _tradeAttempts.TryGetValue(key, out var count);
            _tradeAttempts[key] = count + 1;

            // Desperation discount: 100% -> 85% -> 70%, floored at mortgage value (since mortgaging beats selling below it).
            var discount = count switch
            {
                0 => 1.00,
                1 => 0.85,
                _ => 0.70
            };
            var baseAsk = Math.Min(target.Cash, Math.Max(tile.Price, (int)Math.Ceiling(avgBoardThreat * 2)));
            var askingCash = Math.Max(tile.MortgageValue, (int)Math.Ceiling(baseAsk * discount));

            return new GameAction.ProposeTrade(
                target.Id,
                OfferedCash: 0,
                RequestedCash: askingCash,
                OfferedPositions: [tile.Position],
                RequestedPositions: []);
        }

        return null;
    }
}
