using Monopoly.Core.Data;
using Monopoly.Tui;

namespace Monopoly.Tui.Tests;

public sealed class OnlineActionFormatterTests
{
    private static readonly EditionData Uk = EditionLoader.Load("uk");

    [Fact]
    public void Format_BuyAndDecline_IncludeTileNameAndPrice()
    {
        Assert.Equal("Buy The Angel Islington (£100)", OnlineActionFormatter.Format("BuyProperty", 6, null, Uk.Board.Tiles, Uk.CurrencySymbol));
        Assert.Equal("Decline The Angel Islington", OnlineActionFormatter.Format("DeclineProperty", 6, null, Uk.Board.Tiles, Uk.CurrencySymbol));
    }

    [Fact]
    public void Format_PropertyManagementActions_UseTileName()
    {
        Assert.Equal("Build house on Old Kent Road", OnlineActionFormatter.Format("BuildHouse", 1, null, Uk.Board.Tiles, Uk.CurrencySymbol));
        Assert.Equal("Sell house on Old Kent Road", OnlineActionFormatter.Format("SellHouse", 1, null, Uk.Board.Tiles, Uk.CurrencySymbol));
        Assert.Equal("Mortgage Old Kent Road", OnlineActionFormatter.Format("MortgageProperty", 1, null, Uk.Board.Tiles, Uk.CurrencySymbol));
        Assert.Equal("Unmortgage Old Kent Road", OnlineActionFormatter.Format("UnmortgageProperty", 1, null, Uk.Board.Tiles, Uk.CurrencySymbol));
    }

    [Fact]
    public void Format_AuctionJailAndTurnActions_UseExpectedLabels()
    {
        Assert.Equal("Bid £120", OnlineActionFormatter.Format("PlaceBid", 6, 120, Uk.Board.Tiles, Uk.CurrencySymbol));
        Assert.Equal("Pass auction", OnlineActionFormatter.Format("PassAuction", 6, null, Uk.Board.Tiles, Uk.CurrencySymbol));
        Assert.Equal("Pay jail fine (£50)", OnlineActionFormatter.Format("PayJailFine", null, null, Uk.Board.Tiles, Uk.CurrencySymbol));
        Assert.Equal("Use Get Out of Jail Free card", OnlineActionFormatter.Format("UseGetOutOfJailFreeCard", null, null, Uk.Board.Tiles, Uk.CurrencySymbol));
        Assert.Equal("Roll for double", OnlineActionFormatter.Format("RollForJailDouble", null, null, Uk.Board.Tiles, Uk.CurrencySymbol));
        Assert.Equal("End turn", OnlineActionFormatter.Format("EndTurn", null, null, Uk.Board.Tiles, Uk.CurrencySymbol));
    }

    [Fact]
    public void Format_UnknownAction_FallsBackCleanly()
    {
        Assert.Equal("CustomAction (Mayfair)", OnlineActionFormatter.Format("CustomAction", 39, null, Uk.Board.Tiles, Uk.CurrencySymbol));
        Assert.Equal("CustomAction", OnlineActionFormatter.Format("CustomAction", null, null, Uk.Board.Tiles, Uk.CurrencySymbol));
    }

    [Fact]
    public void ParseAction_CoversAllKnownKindsAndFallback()
    {
        var fromId = new Monopoly.Core.Model.AccountId(Guid.NewGuid());
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.BuyProperty(6), OnlineActionFormatter.ParseAction("BuyProperty", 6, null));
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.DeclineProperty(6), OnlineActionFormatter.ParseAction("DeclineProperty", 6, null));
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.BuildHouse(1), OnlineActionFormatter.ParseAction("BuildHouse", 1, null));
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.SellHouse(1), OnlineActionFormatter.ParseAction("SellHouse", 1, null));
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.MortgageProperty(1), OnlineActionFormatter.ParseAction("MortgageProperty", 1, null));
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.UnmortgageProperty(1), OnlineActionFormatter.ParseAction("UnmortgageProperty", 1, null));
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.PlaceBid(6, 120), OnlineActionFormatter.ParseAction("PlaceBid", 6, 120));
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.PassAuction(6), OnlineActionFormatter.ParseAction("PassAuction", 6, null));
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.PayJailFine(), OnlineActionFormatter.ParseAction("PayJailFine", null, null));
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.UseGetOutOfJailFreeCard(), OnlineActionFormatter.ParseAction("UseGetOutOfJailFreeCard", null, null));
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.RollForJailDouble(), OnlineActionFormatter.ParseAction("RollForJailDouble", null, null));
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.PayIncomeTaxFlat(200), OnlineActionFormatter.ParseAction("PayIncomeTaxFlat", null, 200));
        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.PayIncomeTaxPercent(150), OnlineActionFormatter.ParseAction("PayIncomeTaxPercent", null, 150));

        var accept = Assert.IsType<Monopoly.Core.Abstractions.GameAction.AcceptTrade>(
            OnlineActionFormatter.ParseAction("AcceptTrade", null, null, fromId, 100, 50, [1], [6]));
        Assert.Equal(fromId, accept.FromPlayerId);
        Assert.Equal(100, accept.OfferedCash);
        Assert.Equal(50, accept.RequestedCash);
        Assert.Equal([1], accept.OfferedPositions);
        Assert.Equal([6], accept.RequestedPositions);

        var reject = Assert.IsType<Monopoly.Core.Abstractions.GameAction.RejectTrade>(
            OnlineActionFormatter.ParseAction("RejectTrade", null, null, fromId, 20, 0, [3], null));
        Assert.Equal(fromId, reject.FromPlayerId);
        Assert.Equal(20, reject.OfferedCash);
        Assert.Equal([3], reject.OfferedPositions);

        Assert.Equal(new Monopoly.Core.Abstractions.GameAction.EndTurnManagement(), OnlineActionFormatter.ParseAction("Unknown", null, null));
    }
}
