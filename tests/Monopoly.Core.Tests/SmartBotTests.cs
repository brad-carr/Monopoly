using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;
using Monopoly.Core.Players;

namespace Monopoly.Core.Tests;

public class SmartBotTests
{
    [Fact]
    public void SmartBotWeights_JsonRoundTrip_PreservesAllFields()
    {
        var original = new SmartBotWeights(
            MinCashReserve: 42,
            BuyValueMultiplier: 1.35,
            CompleteMonopolyBonus: 2.5,
            BlockMonopolyBonus: 1.7,
            MaxAuctionBidRatio: 1.2,
            BuildCashBuffer: 95,
            JailExitCashThreshold: 400,
            TradeFairnessRatio: 1.05,
            TradeCashFlexibility: 0.85,
            TradeMonopolyMultiplier: 2.4);

        var json = original.ToJson();
        var restored = SmartBotWeights.FromJson(json);

        Assert.Equal(original, restored);
    }

    [Fact]
    public void SmartBotWeights_Mutate_StaysWithinValidBounds()
    {
        var rng = new Random(99);
        var weights = new SmartBotWeights();

        for (var i = 0; i < 50; i++)
        {
            weights = weights.Mutate(rng, strength: 0.5);
            Assert.InRange(weights.MinCashReserve, 0, 800);
            Assert.InRange(weights.BuyValueMultiplier, 0.3, 2.5);
            Assert.InRange(weights.CompleteMonopolyBonus, 1.0, 4.0);
            Assert.InRange(weights.BlockMonopolyBonus, 1.0, 3.5);
            Assert.InRange(weights.MaxAuctionBidRatio, 0.5, 2.5);
            Assert.InRange(weights.BuildCashBuffer, 0, 700);
            Assert.InRange(weights.JailExitCashThreshold, 100, 1500);
            Assert.InRange(weights.TradeFairnessRatio, 0.7, 2.0);
            Assert.InRange(weights.TradeCashFlexibility, 0.1, 1.5);
            Assert.InRange(weights.TradeMonopolyMultiplier, 1.0, 4.0);
        }
    }

    [Fact]
    public async Task SmartBot_EvaluatesTradeAccordingToFairnessRatio()
    {
        var board = UkEditionLoader.LoadBoard();
        var p1 = new PlayerSnapshot(PlayerId.New(), "Smart", "Hat", 1000, 0, false, 0, 0, false, []);
        var view = new GameView(1, p1.Id, board.Tiles, [p1], [], 32, 12);
        var actions = new GameAction[] { new GameAction.AcceptTrade(), new GameAction.RejectTrade() };

        var generousBot = new SmartBot("Smart", "Hat", new SmartBotWeights(TradeFairnessRatio: 0.8));
        var strictBot = new SmartBot("Smart", "Hat", new SmartBotWeights(TradeFairnessRatio: 2.0));

        Assert.IsType<GameAction.AcceptTrade>(await generousBot.ChooseActionAsync(view, actions));
        Assert.IsType<GameAction.RejectTrade>(await strictBot.ChooseActionAsync(view, actions));
    }

    [Fact]
    public async Task SmartBot_ProposesMonopolyTradeOnce_AndDoesNotRepeat()
    {
        var board = UkEditionLoader.LoadBoard();
        var smartId = PlayerId.New();
        var opponentId = PlayerId.New();

        // Brown group is pos 1 (Old Kent Rd, owned by Smart) and pos 3 (Whitechapel Rd, owned by Opponent)
        var smartSnap = new PlayerSnapshot(smartId, "Smart", "Hat", 1000, 0, false, 0, 0, false, [1]);
        var oppSnap = new PlayerSnapshot(opponentId, "Opp", "Car", 1000, 0, false, 0, 0, false, [3]);
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(
                t.Position,
                t.Position == 1 ? smartId : t.Position == 3 ? opponentId : null,
                0,
                false))
            .ToArray();
        var view = new GameView(5, smartId, board.Tiles, [smartSnap, oppSnap], props, 32, 12);

        var bot = new SmartBot("Smart", "Hat", new SmartBotWeights(MinCashReserve: 50, TradeMonopolyMultiplier: 2.2));
        var actions = new GameAction[] { new GameAction.EndTurnManagement() };

        var firstChoice = await bot.ChooseActionAsync(view, actions);
        var proposal = Assert.IsType<GameAction.ProposeTrade>(firstChoice);
        Assert.Equal(opponentId, proposal.TargetPlayerId);
        Assert.Equal([3], proposal.RequestedPositions);
        Assert.True(proposal.OfferedCash >= board.GetTile(3).Price);

        // Second call with identical state should NOT repeat the same proposal
        var secondChoice = await bot.ChooseActionAsync(view, actions);
        Assert.IsType<GameAction.EndTurnManagement>(secondChoice);
    }
}
