using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Model;
using Monopoly.Core.Players;

namespace Monopoly.Core.Tests;

public sealed class BotPersonasTests
{
    private static GameView MakeView(int cash = 500)
    {
        var tiles = UkEditionLoader.LoadBoard().Tiles;
        var meId = AccountId.New();
        var otherId = AccountId.New();
        var players = new List<AccountSnapshot>
        {
            new(meId, "Bot", "Hat", cash, 0, false, 0, 0, false, []),
            new(otherId, "Other", "Car", 500, 0, false, 0, 0, false, []),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        return new GameView(1, meId, tiles, players, props, 32, 12);
    }

    [Fact]
    public async Task AlwaysBuyBot_CoversMetadataTradesAuctionsAndPriorities()
    {
        var bot = new AlwaysBuyBot("Wallace", "Hat");
        Assert.Equal("Wallace", bot.Name);
        Assert.Equal("Hat", bot.Token);
        Assert.Contains("Wallace", bot.Description);
        Assert.NotEmpty(bot.VictoryCatchPhrases);

        var view = MakeView(500);
        var otherId = view.Players[1].Id;

        // Trade: exact 0.9 ratio boundary accepts; below rejects
        var acceptFair = new GameAction.AcceptTrade(otherId, 90, 100, [], []);
        var reject = new GameAction.RejectTrade(otherId);
        Assert.IsType<GameAction.AcceptTrade>(await bot.ChooseActionAsync(view, [acceptFair, reject]));

        var acceptUnfair = new GameAction.AcceptTrade(otherId, 89, 100, [], []);
        Assert.IsType<GameAction.RejectTrade>(await bot.ChooseActionAsync(view, [acceptUnfair, reject]));

        // Trade with positions and 0 given accepts
        var freeGift = new GameAction.AcceptTrade(otherId, 0, 0, [1], []);
        Assert.IsType<GameAction.AcceptTrade>(await bot.ChooseActionAsync(view, [freeGift, reject]));

        // Auction: <= price bids; > price passes; no bid passes
        var pass = new GameAction.PassAuction(1); // Old Kent £60
        Assert.IsType<GameAction.PlaceBid>(await bot.ChooseActionAsync(view, [new GameAction.PlaceBid(1, 60), pass]));
        Assert.IsType<GameAction.PassAuction>(await bot.ChooseActionAsync(view, [new GameAction.PlaceBid(1, 61), pass]));
        Assert.IsType<GameAction.PassAuction>(await bot.ChooseActionAsync(view, [pass]));

        // Priority chain
        var buy = new GameAction.BuyProperty(1);
        var build = new GameAction.BuildHouse(1);
        var unmort = new GameAction.UnmortgageProperty(1);
        var jailCard = new GameAction.UseGetOutOfJailFreeCard();
        var end = new GameAction.EndTurnManagement();
        var sell = new GameAction.SellHouse(1);
        var mort = new GameAction.MortgageProperty(1);
        var payFine = new GameAction.PayJailFine();

        Assert.Equal(buy, await bot.ChooseActionAsync(view, [payFine, mort, sell, end, jailCard, unmort, build, buy]));
        Assert.Equal(build, await bot.ChooseActionAsync(view, [payFine, mort, sell, end, jailCard, unmort, build]));
        Assert.Equal(unmort, await bot.ChooseActionAsync(view, [payFine, mort, sell, end, jailCard, unmort]));
        Assert.Equal(jailCard, await bot.ChooseActionAsync(view, [payFine, mort, sell, end, jailCard]));
        Assert.Equal(end, await bot.ChooseActionAsync(view, [payFine, mort, sell, end]));
        Assert.Equal(sell, await bot.ChooseActionAsync(view, [payFine, mort, sell]));
        Assert.Equal(mort, await bot.ChooseActionAsync(view, [payFine, mort]));
        Assert.Equal(payFine, await bot.ChooseActionAsync(view, [payFine]));
    }

    [Fact]
    public async Task CautiousBot_CoversMetadataTradesBuysAuctionsAndPriorities()
    {
        var bot = new CautiousBot("Sméagol", "Ring", minCashReserve: 300);
        Assert.Equal("Sméagol", bot.Name);
        Assert.Equal("Ring", bot.Token);
        Assert.Contains("£300", bot.Description);
        Assert.NotEmpty(bot.VictoryCatchPhrases);

        var otherId = MakeView(500).Players[1].Id;
        var reject = new GameAction.RejectTrade(otherId);

        // Trade: cash after >= 300 AND ratio >= 1.2
        var view = MakeView(400);
        Assert.IsType<GameAction.AcceptTrade>(await bot.ChooseActionAsync(view, [new GameAction.AcceptTrade(otherId, 120, 100, [], []), reject]));
        // Fails ratio
        Assert.IsType<GameAction.RejectTrade>(await bot.ChooseActionAsync(view, [new GameAction.AcceptTrade(otherId, 119, 100, [], []), reject]));
        // Fails reserve (300 + 120 - 150 = 270 < 300)
        Assert.IsType<GameAction.RejectTrade>(await bot.ChooseActionAsync(MakeView(300), [new GameAction.AcceptTrade(otherId, 120, 150, [], []), reject]));

        // BuyProperty respects reserve boundary (360 - 60 == 300 buys; 359 - 60 == 299 declines)
        var buy = new GameAction.BuyProperty(1);
        var decline = new GameAction.DeclineProperty(1);
        Assert.Equal(buy, await bot.ChooseActionAsync(MakeView(360), [buy, decline]));
        Assert.Equal(decline, await bot.ChooseActionAsync(MakeView(359), [buy, decline]));

        // Auction: <= 75% of price (£60 * 0.75 = £45) AND cash - bid >= 300
        var pass = new GameAction.PassAuction(1);
        Assert.IsType<GameAction.PlaceBid>(await bot.ChooseActionAsync(MakeView(345), [new GameAction.PlaceBid(1, 45), pass]));
        Assert.IsType<GameAction.PassAuction>(await bot.ChooseActionAsync(MakeView(345), [new GameAction.PlaceBid(1, 46), pass]));
        Assert.IsType<GameAction.PassAuction>(await bot.ChooseActionAsync(MakeView(344), [new GameAction.PlaceBid(1, 45), pass]));
        Assert.IsType<GameAction.PassAuction>(await bot.ChooseActionAsync(MakeView(500), [pass]));

        // BuildHouse (Old Kent house cost £50) respects reserve; otherwise falls through
        var build = new GameAction.BuildHouse(1);
        var end = new GameAction.EndTurnManagement();
        var sell = new GameAction.SellHouse(1);
        var mort = new GameAction.MortgageProperty(1);
        var payFine = new GameAction.PayJailFine();

        Assert.Equal(build, await bot.ChooseActionAsync(MakeView(350), [end, build]));
        Assert.Equal(end, await bot.ChooseActionAsync(MakeView(349), [sell, end, build]));
        Assert.Equal(sell, await bot.ChooseActionAsync(MakeView(349), [mort, sell]));
        Assert.Equal(mort, await bot.ChooseActionAsync(MakeView(349), [payFine, mort]));
        Assert.Equal(payFine, await bot.ChooseActionAsync(MakeView(349), [payFine]));
    }
}
