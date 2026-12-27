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
            TradeMonopolyMultiplier: 2.4,
            RiskAppetite: 0.25);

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
        var smartId = AccountId.New();
        var oppId = AccountId.New();
        var p1 = new AccountSnapshot(smartId, "Smart", "Hat", 1000, 0, false, 0, 0, false, [1]);
        var p2 = new AccountSnapshot(oppId, "Opp", "Car", 1000, 0, false, 0, 0, false, []);
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(t.Position, t.Position == 1 ? smartId : null, 0, false))
            .ToArray();
        var view = new GameView(1, smartId, board.Tiles, [p1, p2], props, 32, 12);

        // Opp offers £200 for Old Kent Road (£60)
        var actions = new GameAction[]
        {
            new GameAction.AcceptTrade(oppId, OfferedCash: 200, RequestedCash: 0, OfferedPositions: [], RequestedPositions: [1]),
            new GameAction.RejectTrade(oppId, OfferedCash: 200, RequestedCash: 0, OfferedPositions: [], RequestedPositions: [1])
        };

        var generousBot = new SmartBot("Smart", "Hat", new SmartBotWeights(TradeFairnessRatio: 1.0, TradeCashFlexibility: 1.0, TradeMonopolyMultiplier: 1.0));
        var strictBot = new SmartBot("Smart", "Hat", new SmartBotWeights(TradeFairnessRatio: 5.0, TradeCashFlexibility: 0.5, TradeMonopolyMultiplier: 1.0));

        Assert.IsType<GameAction.AcceptTrade>(await generousBot.ChooseActionAsync(view, actions));
        Assert.IsType<GameAction.RejectTrade>(await strictBot.ChooseActionAsync(view, actions));
    }

    [Fact]
    public async Task SmartBot_RefusesToHandMonopolyToAheadOpponent_EvenForHugeCash()
    {
        var board = UkEditionLoader.LoadBoard();
        var smartId = AccountId.New();
        var leaderId = AccountId.New();

        // Dark Blue: Park Lane (37) owned by leader, Mayfair (39) owned by SmartBot
        var smartSnap = new AccountSnapshot(smartId, "Smart", "Hat", 500, 0, false, 0, 0, false, [39]);
        var leaderSnap = new AccountSnapshot(leaderId, "Leader", "Car", 20000, 0, false, 0, 0, false, [37]);
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(
                t.Position,
                t.Position == 39 ? smartId : t.Position == 37 ? leaderId : null,
                0,
                false))
            .ToArray();
        var view = new GameView(10, smartId, board.Tiles, [smartSnap, leaderSnap], props, 32, 12);

        var bot = new SmartBot("Smart", "Hat", new SmartBotWeights(TradeFairnessRatio: 0.5, TradeCashFlexibility: 1.0));
        var actions = new GameAction[]
        {
            new GameAction.AcceptTrade(leaderId, OfferedCash: 20000, RequestedCash: 0, OfferedPositions: [], RequestedPositions: [39]),
            new GameAction.RejectTrade(leaderId, OfferedCash: 20000, RequestedCash: 0, OfferedPositions: [], RequestedPositions: [39])
        };

        Assert.IsType<GameAction.RejectTrade>(await bot.ChooseActionAsync(view, actions));
    }

    [Fact]
    public async Task SmartBot_ProposesMonopolyTradeOnce_AndDoesNotRepeat()
    {
        var board = UkEditionLoader.LoadBoard();
        var smartId = AccountId.New();
        var opponentId = AccountId.New();

        // Brown group is pos 1 (Old Kent Rd, owned by Smart) and pos 3 (Whitechapel Rd, owned by Opponent)
        var smartSnap = new AccountSnapshot(smartId, "Smart", "Hat", 1000, 0, false, 0, 0, false, [1]);
        var oppSnap = new AccountSnapshot(opponentId, "Opp", "Car", 1000, 0, false, 0, 0, false, [3]);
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
        var p1 = Assert.IsType<GameAction.ProposeTrade>(firstChoice);
        Assert.Equal(opponentId, p1.TargetPlayerId);
        Assert.Equal([3], p1.RequestedPositions);
        Assert.True(p1.OfferedCash >= board.GetTile(3).Price);

        // Escalates on follow-up attempts (70% -> 85% -> 100%)
        var p2 = Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(view, actions));
        var p3 = Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(view, actions));
        Assert.True(p2.OfferedCash >= p1.OfferedCash);
        Assert.True(p3.OfferedCash >= p2.OfferedCash);

        // Stops after max attempts (3) so it does not spam forever
        var fourthChoice = await bot.ChooseActionAsync(view, actions);
        Assert.IsType<GameAction.EndTurnManagement>(fourthChoice);
    }

    [Fact]
    public async Task AcceptsMassiveSurvivalLifeline_EvenIfItGrantsOpponentMonopoly()
    {
        var board = UkEditionLoader.LoadBoard();
        var bradId = AccountId.New();
        var dianaId = AccountId.New();

        // Brad holds hotels on Red (21, 23, 24) plus Bow St (16) and Vine St (19), and offers £6000 + Euston Rd (8) for Marlborough St (18)
        var brad = new AccountSnapshot(bradId, "Brad", "Battleship", 7000, 0, false, 0, 0, false, [8, 16, 19, 21, 23, 24]);
        var diana = new AccountSnapshot(dianaId, "Diana", "Boot", 150, 10, false, 0, 0, false, [18]);
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(
                t.Position,
                t.Position is 8 or 16 or 19 or 21 or 23 or 24 ? bradId : t.Position == 18 ? dianaId : null,
                t.Position is 21 or 23 or 24 ? 5 : 0,
                false))
            .ToArray();

        var view = new GameView(339, dianaId, board.Tiles, [brad, diana], props, 32, 12);
        var bot = new SmartBot("Diana", "Boot", new SmartBotWeights());
        var accept = new GameAction.AcceptTrade(bradId, 6000, 0, [8], [18]);
        var reject = new GameAction.RejectTrade(bradId, 6000, 0, [8], [18]);

        var choice = await bot.ChooseActionAsync(view, [accept, reject]);

        Assert.IsType<GameAction.AcceptTrade>(choice);
    }

    [Fact]
    public async Task TradeAttempts_ResetOnNewGameTurn1()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var bobId = AccountId.New();
        var alice = new AccountSnapshot(aliceId, "Alice", "Hat", 1000, 0, false, 0, 0, false, [1]);
        var bob = new AccountSnapshot(bobId, "Bob", "Car", 1000, 0, false, 0, 0, false, [3]);
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(t.Position, t.Position == 1 ? aliceId : t.Position == 3 ? bobId : null, 0, false))
            .ToArray();

        var bot = new SmartBot("Alice", "Hat", new SmartBotWeights { MinCashReserve = 100 });
        var actions = new GameAction[] { new GameAction.EndTurnManagement() };
        var lateView = new GameView(50, aliceId, board.Tiles, [alice, bob], props, 32, 12);

        // Exhaust all 3 trade attempts in game 1
        Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(lateView, actions));
        Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(lateView, actions));
        Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(lateView, actions));
        Assert.IsType<GameAction.EndTurnManagement>(await bot.ChooseActionAsync(lateView, actions));

        // New game (Turn 1) resets _tradeAttempts so bot can propose trades again
        var newGameView = lateView with { TurnNumber = 1 };
        Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(newGameView, actions));
    }

    [Fact]
    public async Task TryBuildMonopolyTrade_DoesNotOfferSweetenerFromColorGroupWithBuildings()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var bobId = AccountId.New();

        // Alice owns Brown (1, 3) with 1 house on Whitechapel (3) and 0 on Old Kent (1),
        // plus Strand (21) and Fleet St (23) wanting Trafalgar Sq (24) from Bob.
        // Bob owns Euston Rd (8), Old Kent Rd (1) would complete nothing for Bob, so give Bob Light Blue (6, 8)
        // and Alice owns Brown (1, 3) with house on 3, while Bob owns 24 (target).
        // Make Alice's candidate sweetener 1 (Old Kent) have EvaluateStrategicFactor(bob, 1) > 1.0 by giving Bob nothing? No:
        // Give Bob position 1's sibling? Instead use Light Blue (6, 8, 9): Alice owns 6 (0 houses), 8 (1 house), 9 (0 houses).
        // For opponent strategic factor > 1.0, use `me.OwnedPositions` containing 1 (0 houses) and 3 (1 house) and give Bob none -> 1.0?
        // Actually in SmartBot, EvaluateStrategicFactor returns > 1.0 when opponent owns >= 1 of the group OR for a station/utility.
        // So give Alice 6, 8, 9 (house on 8), and give Bob 24 (target) + wait: if Alice owns 6,8,9 Bob owns 0 of LB.
        // Easiest: give Alice 6 (0 houses), 8 (1 house); Bob owns 9 (Light Blue) and 24 (Red).
        // Then EvaluateStrategicFactor(bob, tile 6) > 1.0, and tile 6 has Houses == 0 while sibling 8 has Houses == 1!
        var alice = new AccountSnapshot(aliceId, "Alice", "Hat", 1000, 0, false, 0, 0, false, [6, 8, 21, 23]);
        var bob = new AccountSnapshot(bobId, "Bob", "Car", 1000, 0, false, 0, 0, false, [9, 24]);
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => t.Position switch
            {
                6 => new PropertySnapshot(t.Position, aliceId, 0, false),
                8 => new PropertySnapshot(t.Position, aliceId, 1, false),
                21 => new PropertySnapshot(t.Position, aliceId, 0, false),
                23 => new PropertySnapshot(t.Position, aliceId, 0, false),
                9 => new PropertySnapshot(t.Position, bobId, 0, false),
                24 => new PropertySnapshot(t.Position, bobId, 0, false),
                _ => new PropertySnapshot(t.Position, null, 0, false)
            })
            .ToArray();

        var view = new GameView(20, aliceId, board.Tiles, [alice, bob], props, 31, 12);
        var bot = new SmartBot("Alice", "Hat", new SmartBotWeights { MinCashReserve = 100 });
        var actions = new GameAction[] { new GameAction.EndTurnManagement() };

        // Attempt 1 (70%, no sweetener), Attempt 2 (85%, sweetener eligible)
        await bot.ChooseActionAsync(view, actions);
        var second = Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(view, actions));

        Assert.DoesNotContain(6, second.OfferedPositions);
    }

    [Fact]
    public async Task CashStrappedBot_ProactivelyOffersFireSale_ToMonopolyCompleter()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var bradId = AccountId.New();
        var dianaId = AccountId.New();

        // Alice is down to £48 facing Brad's Red hotels (21, 23, 24).
        // Brad also holds Bow St (16) and Vine St (19), so Marlborough St (18) completes Brad's Orange monopoly.
        var alice = new AccountSnapshot(aliceId, "Alice", "Top Hat", 48, 35, false, 0, 0, false, [18]);
        var brad = new AccountSnapshot(bradId, "Brad", "Battleship", 13747, 24, false, 0, 0, false, [16, 19, 21, 23, 24]);
        var diana = new AccountSnapshot(dianaId, "Diana", "Boot", 506, 31, false, 0, 0, false, [1, 3]);
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(
                t.Position,
                t.Position == 18 ? aliceId :
                t.Position is 16 or 19 or 21 or 23 or 24 ? bradId :
                t.Position is 1 or 3 ? dianaId : null,
                t.Position is 21 or 23 or 24 ? 5 : 0,
                false))
            .ToArray();

        var view = new GameView(482, aliceId, board.Tiles, [brad, alice, diana], props, 32, 9);
        var bot = new SmartBot("Alice", "Top Hat", new SmartBotWeights());

        var choice = await bot.ChooseActionAsync(view, [new GameAction.EndTurnManagement()]);

        var trade = Assert.IsType<GameAction.ProposeTrade>(choice);
        Assert.Equal(bradId, trade.TargetPlayerId);
        Assert.Equal([18], trade.OfferedPositions);
        Assert.True(trade.RequestedCash >= board.GetTile(18).Price);
        Assert.Equal(0, trade.OfferedCash);
    }

    [Fact]
    public async Task CashStrappedBot_FireSale_DiscountsAskingPriceOnRetriesAndStopsAfter3()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var bradId = AccountId.New();

        var alice = new AccountSnapshot(aliceId, "Alice", "Top Hat", 48, 35, false, 0, 0, false, [18]);
        var brad = new AccountSnapshot(bradId, "Brad", "Battleship", 5000, 24, false, 0, 0, false, [16, 19, 21, 23, 24]);
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(
                t.Position,
                t.Position == 18 ? aliceId : t.Position is 16 or 19 or 21 or 23 or 24 ? bradId : null,
                t.Position is 21 or 23 or 24 ? 5 : 0,
                false))
            .ToArray();

        var view = new GameView(482, aliceId, board.Tiles, [brad, alice], props, 32, 9);
        var bot = new SmartBot("Alice", "Top Hat", new SmartBotWeights());
        var actions = new GameAction[] { new GameAction.EndTurnManagement() };

        var p1 = Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(view, actions));
        var p2 = Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(view, actions));
        var p3 = Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(view, actions));
        var fourth = await bot.ChooseActionAsync(view, actions);

        Assert.True(p2.RequestedCash < p1.RequestedCash);
        Assert.True(p3.RequestedCash < p2.RequestedCash);
        Assert.True(p3.RequestedCash >= board.GetTile(18).MortgageValue);
        Assert.IsType<GameAction.EndTurnManagement>(fourth);
    }

    [Fact]
    public async Task CashStrappedBot_FireSale_StillDiscountsWhenInitialAskIsCappedByTargetCash()
    {
        var board = UkEditionLoader.LoadBoard();
        var dianaId = AccountId.New();
        var bradId = AccountId.New();

        // Diana holds Bond St (34, mortgage 160), Brad has only £549 cash but huge hotel rents
        var diana = new AccountSnapshot(dianaId, "Diana", "Boot", 48, 35, false, 0, 0, false, [34]);
        var brad = new AccountSnapshot(bradId, "Brad", "Battleship", 549, 24, false, 0, 0, false, [37, 39]);
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(
                t.Position,
                t.Position == 34 ? dianaId : t.Position is 37 or 39 ? bradId : null,
                t.Position is 37 or 39 ? 5 : 0,
                false))
            .ToArray();

        var view = new GameView(200, dianaId, board.Tiles, [brad, diana], props, 32, 10);
        var bot = new SmartBot("Diana", "Boot", new SmartBotWeights());
        var actions = new GameAction[] { new GameAction.EndTurnManagement() };

        var p1 = Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(view, actions));
        var p2 = Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(view, actions));
        var p3 = Assert.IsType<GameAction.ProposeTrade>(await bot.ChooseActionAsync(view, actions));

        Assert.Equal(549, p1.RequestedCash);
        Assert.True(p2.RequestedCash < p1.RequestedCash);
        Assert.True(p3.RequestedCash < p2.RequestedCash);
    }
}
