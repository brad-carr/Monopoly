using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Model;
using Monopoly.Core.Players;

namespace Monopoly.Core.Tests;

public sealed class SmartBotUnitTests
{
    private static GameView MakeView(int cash = 1500, int turn = 1, bool inJail = false, int jailCards = 0, IReadOnlyList<int>? myOwned = null, IReadOnlyList<int>? otherOwned = null)
    {
        var tiles = UkEditionLoader.LoadBoard().Tiles;
        var meId = AccountId.New();
        var otherId = AccountId.New();
        var ownedMe = myOwned ?? [];
        var ownedOther = otherOwned ?? [];
        var players = new List<AccountSnapshot>
        {
            new(meId, "Smart", "Hat", cash, inJail ? 10 : 0, inJail, 0, jailCards, false, ownedMe),
            new(otherId, "Other", "Car", 1500, 0, false, 0, 0, false, ownedOther),
        };
        var props = tiles.Select(t =>
            ownedMe.Contains(t.Position) ? new PropertySnapshot(t.Position, meId, 0, false)
            : ownedOther.Contains(t.Position) ? new PropertySnapshot(t.Position, otherId, 0, false)
            : new PropertySnapshot(t.Position, null, 0, false)).ToList();
        return new GameView(turn, meId, tiles, players, props, 32, 12);
    }

    [Fact]
    public void SmartBotWeights_SerializesDeserializesAndMutatesWithinBounds()
    {
        var w = new SmartBotWeights(MinCashReserve: 250, BuyValueMultiplier: 1.25);
        var json = w.ToJson();
        var restored = SmartBotWeights.FromJson(json);
        Assert.Equal(250, restored.MinCashReserve);
        Assert.Equal(1.25, restored.BuyValueMultiplier);

        Assert.Throws<InvalidOperationException>(() => SmartBotWeights.FromJson("null"));

        var rng = new Random(123);
        var mutated = w.Mutate(rng, strength: 0.5);
        Assert.InRange(mutated.MinCashReserve, 0, 800);
        Assert.InRange(mutated.BuyValueMultiplier, 0.3, 2.5);
        Assert.InRange(mutated.CompleteMonopolyBonus, 1.0, 4.0);
        Assert.InRange(mutated.BlockMonopolyBonus, 1.0, 3.5);
        Assert.InRange(mutated.MaxAuctionBidRatio, 0.5, 2.5);
        Assert.InRange(mutated.BuildCashBuffer, 0, 700);
        Assert.InRange(mutated.JailExitCashThreshold, 100, 1500);
        Assert.InRange(mutated.TradeFairnessRatio, 0.7, 2.0);
        Assert.InRange(mutated.TradeCashFlexibility, 0.1, 1.5);
        Assert.InRange(mutated.TradeMonopolyMultiplier, 1.0, 4.0);
        Assert.InRange(mutated.RiskAppetite, 0.0, 0.6);
    }

    [Fact]
    public async Task SmartBot_CoversMetadataBuyAuctionJailAndTurnReset()
    {
        var bot = new SmartBot("Shark", "Boot");
        Assert.Equal("Shark", bot.Name);
        Assert.Equal("Boot", bot.Token);
        Assert.Contains("SmartBot", bot.Description);
        Assert.NotEmpty(bot.VictoryCatchPhrases);
        Assert.NotNull(bot.Weights);

        // Custom metadata
        var custom = new SmartBot("Fox", "Car", new SmartBotWeights(), "Custom desc", ["Win!"]);
        Assert.Equal("Custom desc", custom.Description);
        Assert.Equal(["Win!"], custom.VictoryCatchPhrases);

        // Buy when plenty of cash; decline when broke
        var richView = MakeView(cash: 1500, turn: 5);
        var buy = new GameAction.BuyProperty(39); // Mayfair £400
        var decline = new GameAction.DeclineProperty(39);
        Assert.Equal(buy, await bot.ChooseActionAsync(richView, [buy, decline]));
        Assert.Equal(decline, await bot.ChooseActionAsync(MakeView(cash: 100, turn: 1), [buy, decline]));

        // Auction: bid when affordable, pass when over ceiling
        var pass = new GameAction.PassAuction(1); // Old Kent £60
        Assert.IsType<GameAction.PlaceBid>(await bot.ChooseActionAsync(MakeView(cash: 1500), [new GameAction.PlaceBid(1, 30), pass]));
        Assert.IsType<GameAction.PassAuction>(await bot.ChooseActionAsync(MakeView(cash: 1500), [new GameAction.PlaceBid(1, 500), pass]));

        // Jail: uses GOOJF card if held
        var card = new GameAction.UseGetOutOfJailFreeCard();
        var fine = new GameAction.PayJailFine();
        var roll = new GameAction.RollForJailDouble();
        Assert.Equal(card, await bot.ChooseActionAsync(MakeView(cash: 1500, inJail: true, jailCards: 1), [fine, roll, card]));
    }

    [Fact]
    public async Task ChooseActionAsync_IncomeTax_PicksCheaperOption()
    {
        var bot = new SmartBot("Shark", "Boot");
        var view = MakeView(cash: 1500);
        var flat = new GameAction.PayIncomeTaxFlat(200);
        var pctLow = new GameAction.PayIncomeTaxPercent(150);
        var pctHigh = new GameAction.PayIncomeTaxPercent(250);

        Assert.Equal(pctLow, await bot.ChooseActionAsync(view, [flat, pctLow]));
        Assert.Equal(flat, await bot.ChooseActionAsync(view, [flat, pctHigh]));
        Assert.Equal(flat, await bot.ChooseActionAsync(view, [flat, new GameAction.PayIncomeTaxPercent(200)]));
    }

    [Fact]
    public void EstimateLongTermValue_CoversRentlessNormalOrangeAndMonopoly()
    {
        var view = MakeView(cash: 1500);
        var me = view.Players[0];

        // Rentless tile returns base price
        var goTile = view.Tiles[0];
        Assert.Equal(goTile.Price, SmartBot.EstimateLongTermValue(view, me, goTile));

        // Normal brown tile (position 1)
        var oldKent = view.Tiles[1];
        var normalVal = SmartBot.EstimateLongTermValue(view, me, oldKent, lookaheadTurns: 20);
        Assert.True(normalVal > oldKent.Price);

        // Orange tile (position 16) gets 1.25 traffic multiplier
        var bowSt = view.Tiles[16];
        var orangeVal = SmartBot.EstimateLongTermValue(view, me, bowSt, lookaheadTurns: 20);
        Assert.Equal(bowSt.Price + (1 * 20 * (1.25 / Board.TileCount) * bowSt.Rent![0]), orangeVal, precision: 6);

        // Completing a monopoly (own Whitechapel 3, evaluate Old Kent 1)
        var props = view.Properties
            .Select(p => p.Position == 3 ? p with { OwnerId = me.Id } : p)
            .ToList();
        var monopolyView = view with { Properties = props };
        var monopolyVal = SmartBot.EstimateLongTermValue(monopolyView, me, oldKent, lookaheadTurns: 20);
        var expectedLandings = 1 * 20 * (1.0 / Board.TileCount);
        Assert.Equal((expectedLandings * oldKent.Rent![3]) - (oldKent.HouseCost * 1.5), monopolyVal, precision: 6);
    }
}
