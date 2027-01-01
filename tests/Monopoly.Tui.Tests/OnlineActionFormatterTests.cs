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
}
