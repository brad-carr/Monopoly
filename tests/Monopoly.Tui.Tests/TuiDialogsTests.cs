using System.Text;
using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Model;
using Monopoly.Tui;
using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Views;
using Xunit;

namespace Monopoly.Tui.Tests;

public sealed class TuiDialogsTests
{
    private static string RenderDialogHeadless(Dialog dialog, int cols = 80, int rows = 24)
    {
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(cols, rows);
        dialog.Layout();
        dialog.Draw();

        var sb = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
                sb.Append(contents[r, c].Grapheme);
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static GameView CreateView(int cash = 1500)
    {
        var tiles = UkEditionLoader.LoadBoard().Tiles;
        var aliceId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(aliceId, "Alice", "🎩", cash, 1, false, 0, 0, false, [], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        return new GameView(1, aliceId, tiles, players, props, 32, 12);
    }

    [Fact]
    public void BuyPropertyDialog_ShowsPriceAndNewBalance()
    {
        var view = CreateView(cash: 1500);
        IReadOnlyList<GameAction> actions =
        [
            new GameAction.BuyProperty(1),
            new GameAction.DeclineProperty(1),
        ];

        var (title, prompt) = TuiDialogs.GetPromptForActions(view, actions);
        var (dialog, _) = TuiDialogs.CreateActionDialog(title, prompt, view, actions, _ => { });
        var screen = RenderDialogHeadless(dialog);

        Assert.Contains("Buy Property", screen);
        Assert.Contains("Old Kent Road", screen);
        Assert.Contains("£60", screen);
        Assert.Contains("£1440", screen);
        Assert.Contains("Decline", screen);
        Assert.Contains("Buy £60", screen);
    }

    [Fact]
    public void InJailDialog_ShowsAllOptions()
    {
        var view = CreateView();
        IReadOnlyList<GameAction> actions =
        [
            new GameAction.RollForJailDouble(),
            new GameAction.PayJailFine(),
            new GameAction.UseGetOutOfJailFreeCard(),
        ];

        var (title, prompt) = TuiDialogs.GetPromptForActions(view, actions);
        var (dialog, _) = TuiDialogs.CreateActionDialog(title, prompt, view, actions, _ => { });
        var screen = RenderDialogHeadless(dialog);

        Assert.Contains("In Jail", screen);
        Assert.Contains("Roll Doubles", screen);
        Assert.Contains("Pay £50", screen);
        Assert.Contains("Use Card", screen);
    }

    [Fact]
    public void InJailDialog_HidesFinePreviewAndUnavailableButtons()
    {
        var view = CreateView(cash: 25);
        IReadOnlyList<GameAction> actions = [new GameAction.RollForJailDouble()];

        var (title, prompt) = TuiDialogs.GetPromptForActions(view, actions);
        var (dialog, _) = TuiDialogs.CreateActionDialog(title, prompt, view, actions, _ => { });
        var screen = RenderDialogHeadless(dialog);

        Assert.Contains("Roll Doubles", screen);
        Assert.DoesNotContain("Pay £50", screen);
        Assert.DoesNotContain("Use Card", screen);
        Assert.DoesNotContain("after £50 fine", screen);
    }

    [Theory]
    [InlineData(200, 150, 200, "flat £200")]
    [InlineData(200, 350, 350, "10% of cash")]
    public void IncomeTaxDialog_EnforcesGreaterOfFlatOrPercentWithNoChoice(
        int flatAmount, int percentAmount, int expectedDue, string expectedReason)
    {
        var view = CreateView();
        IReadOnlyList<GameAction> actions =
        [
            new GameAction.PayIncomeTaxFlat(flatAmount),
            new GameAction.PayIncomeTaxPercent(percentAmount),
        ];

        var (title, prompt) = TuiDialogs.GetPromptForActions(view, actions);
        var (dialog, _) = TuiDialogs.CreateActionDialog(title, prompt, view, actions, _ => { });
        var screen = RenderDialogHeadless(dialog);

        Assert.Contains("Income Tax", screen);
        Assert.Contains($"Pay £{expectedDue}", screen);
        Assert.Contains(expectedReason, screen);
        Assert.Contains("greater of £200 or 10%", screen);
    }

    [Fact]
    public void AuctionDialog_ShowsFaceValueAndCurrentBid()
    {
        var view = CreateView();
        IReadOnlyList<GameAction> actions =
        [
            new GameAction.PlaceBid(39, 250, HighBid: 220),
            new GameAction.PassAuction(39),
        ];

        var (title, prompt) = TuiDialogs.GetPromptForActions(view, actions);
        var (dialog, _) = TuiDialogs.CreateActionDialog(title, prompt, view, actions, _ => { });
        var screen = RenderDialogHeadless(dialog);

        Assert.Contains("Auction", screen);
        Assert.Contains("Mayfair", screen);
        Assert.Contains("£400", screen);
        Assert.Contains("£220", screen);
        Assert.Contains("Bid £250", screen);
        Assert.Contains("Pass", screen);
        Assert.Contains("vs face", screen);
    }

    [Fact]
    public void IncomingTradeDialog_ShowsAcceptAndReject()
    {
        var view = CreateView();
        IReadOnlyList<GameAction> actions =
        [
            new GameAction.AcceptTrade(new AccountId(Guid.NewGuid()), 100, 0),
            new GameAction.RejectTrade(new AccountId(Guid.NewGuid()), 100, 0),
        ];

        var (title, prompt) = TuiDialogs.GetPromptForActions(view, actions);
        var (dialog, _) = TuiDialogs.CreateActionDialog(title, prompt, view, actions, _ => { });
        var screen = RenderDialogHeadless(dialog);

        Assert.Contains(" Trade Proposal from ", screen);
        Assert.Contains("Accept", screen);
        Assert.Contains("Reject", screen);
    }

    [Theory]
    [InlineData("buy")]
    [InlineData("jail")]
    [InlineData("tax")]
    [InlineData("auction")]
    [InlineData("raise-funds")]
    [InlineData("incoming-trade")]
    [InlineData("propose-trade")]
    public void Scenario_CreatesValidViewAndRendersDialog(string name)
    {
        var scenario = TuiScenarios.TryCreate(name);
        Assert.NotNull(scenario);

        var (title, prompt) = TuiDialogs.GetPromptForActions(scenario.View, scenario.Actions);
        var (dialog, _) = TuiDialogs.CreateActionDialog(title, prompt, scenario.View, scenario.Actions, _ => { });
        var screen = RenderDialogHeadless(dialog);

        Assert.Contains(title, screen);
    }

    [Fact]
    public void IncomingTradeDialog_ShowsFlowDiagramSummaryAndMonopolyWarning()
    {
        var scenario = TuiScenarios.TryCreate("incoming-trade")!;
        var (dialog, _) = TuiDialogs.CreateActionDialog(
            "Incoming Trade",
            "Review the trade offer:",
            scenario.View,
            scenario.Actions,
            _ => { });

        var screen = RenderDialogHeadless(dialog, cols: 90, rows: 30);

        Assert.Contains("Brad", screen);
        Assert.Contains("Diana", screen);
        Assert.Contains("£357", screen);
        Assert.Contains("Park Lane", screen);
        Assert.Contains("£350", screen);
        Assert.Contains("paid vs", screen);
        Assert.Contains("received", screen);
        Assert.Contains("DarkBlue", screen);
        Assert.Contains("monopoly", screen);
    }

    [Fact]
    public void AuctionDialog_ShowsMonopolyWarningForHighBidder()
    {
        var scenario = TuiScenarios.TryCreate("auction")!;
        var (dialog, _) = TuiDialogs.CreateActionDialog(
            "Auction",
            "Place your bid:",
            scenario.View,
            scenario.Actions,
            _ => { });

        var screen = RenderDialogHeadless(dialog, cols: 90, rows: 30);

        Assert.Contains("Mayfair", screen);
        Assert.Contains("DarkBlue", screen);
        Assert.Contains("monopoly", screen);
    }

    [Fact]
    public void RaiseFundsDialog_ShowsShortfallAlignedProceedsAndButtons()
    {
        var scenario = TuiScenarios.TryCreate("raise-funds")!;
        var (dialog, _) = TuiDialogs.CreateActionDialog(
            "Raise Funds",
            "Raise funds:",
            scenario.View,
            scenario.Actions,
            _ => { });

        var screen = RenderDialogHeadless(dialog, cols: 90, rows: 30);

        Assert.Contains("Raise Funds — Shortfall £1880", screen);
        Assert.Contains("Sell ⌂", screen);
        Assert.Contains("Mortgage", screen);
        Assert.Contains("shortfall: £1880", screen);
        Assert.Contains("Confirm", screen);
        Assert.Contains("Bankrupt", screen);
    }

    [Fact]
    public void RaiseFundsDialog_ElasticRightArrowDistributesEvenlyAcrossSiblings()
    {
        var scenario = TuiScenarios.TryCreate("raise-funds")!;
        var (dialog, _) = TuiDialogs.CreateActionDialog(
            "Raise Funds",
            "Raise funds:",
            scenario.View,
            scenario.Actions,
            _ => { });

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Press right arrow 4 times on Old Kent Road (index 0, sibling is Whitechapel Road index 1)
        // Expected progression: OK 1/2 -> WC 1/2 -> OK 2/2 -> WC 2/2
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorRight);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorRight);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorRight);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorRight);
        app.LayoutAndDraw(true);

        var sb = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < 30; r++)
        {
            for (var c = 0; c < 100; c++)
                sb.Append(contents[r, c].Grapheme);
            sb.AppendLine();
        }
        var screen = sb.ToString();

        Assert.Contains("[2/2]", screen);
        Assert.Contains("Selected: +£100", screen);
    }

    [Fact]
    public void RaiseFundsDialog_DeselectingAfterMortgageDropsSiblingsBackToOne()
    {
        var scenario = TuiScenarios.TryCreate("raise-funds")!;
        var (dialog, _) = TuiDialogs.CreateActionDialog(
            "Raise Funds",
            "Raise funds:",
            scenario.View,
            scenario.Actions,
            _ => { });

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Press right arrow 6 times on Old Kent Road (index 0, sibling is Whitechapel Road index 1)
        // Reaches [M] on both Old Kent Road and Whitechapel Road
        for (var i = 0; i < 6; i++)
            app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorRight);

        // Now deselect Old Kent Road with Space -> invariant pulls Whitechapel Road back to [1/2]
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Space);
        app.LayoutAndDraw(true);

        var sb = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < 30; r++)
        {
            for (var c = 0; c < 100; c++)
                sb.Append(contents[r, c].Grapheme);
            sb.AppendLine();
        }
        var screen = sb.ToString();

        Assert.Contains("[0/2]", screen);
        Assert.Contains("[1/2]", screen);
        Assert.Contains("Selected: +£25", screen);
    }

    [Fact]
    public void RaiseFundsDialog_ElasticLeftArrowDecreasesEvenlyAcrossSiblings()
    {
        var scenario = TuiScenarios.TryCreate("raise-funds")!;
        var (dialog, _) = TuiDialogs.CreateActionDialog(
            "Raise Funds",
            "Raise funds:",
            scenario.View,
            scenario.Actions,
            _ => { });

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Ramp Old Kent Road + Whitechapel Road up to [2/2] each
        for (var i = 0; i < 4; i++)
            app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorRight);

        // Press left arrow 1 time -> Old Kent drops to [1/2], Whitechapel stays [2/2]
        // Press left arrow 2nd time -> Whitechapel drops to [1/2] too (elastic!)
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorLeft);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorLeft);
        app.LayoutAndDraw(true);

        var sb = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < 30; r++)
        {
            for (var c = 0; c < 100; c++)
                sb.Append(contents[r, c].Grapheme);
            sb.AppendLine();
        }
        var screen = sb.ToString();

        Assert.Contains("[1/2]", screen);
        Assert.DoesNotContain("[2/2]", screen);
        Assert.Contains("Selected: +£50", screen);
    }

    [Fact]
    public void ProposeTradeWizard_EnterAdvancesToRequestStepInsteadOfClosing()
    {
        var scenario = TuiScenarios.TryCreate("propose-trade")!;
        GameAction? result = null;
        var (dialog, _) = TuiDialogs.CreateActionDialog(
            "Propose Trade with Alice",
            "Build your trade offer:",
            scenario.View,
            scenario.Actions,
            a => result = a);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        dialog.Layout();
        dialog.Draw();

        // Partner -> Offer -> Request
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.LayoutAndDraw(true);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.LayoutAndDraw(true);

        var sb = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < 30; r++)
        {
            for (var c = 0; c < 100; c++)
                sb.Append(contents[r, c].Grapheme);
            sb.AppendLine();
        }
        var screen = sb.ToString();

        Assert.Null(result);
        Assert.Contains("Select properties to request from Alice:", screen);
    }

    [Fact]
    public void PersistentAuctionDialog_UpdatesInPlaceBetweenRounds()
    {
        var scenario = TuiScenarios.TryCreate("auction")!;
        var aliceId = scenario.View.Players.First(p => p.Name == "Alice").Id;
        var initialBid = scenario.Actions.OfType<GameAction.PlaceBid>().First();

        var (dialog, update) = TuiDialogs.CreatePersistentAuctionDialog(
            scenario.View, initialBid, scenario.Actions, _ => { });

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var nextBid = new GameAction.PlaceBid(39, 440, HighBid: 410, HighBidderId: aliceId);
        update(scenario.View, nextBid, [nextBid, new GameAction.PassAuction(39)], _ => { });
        app.LayoutAndDraw(true);

        var sb = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < 30; r++)
        {
            for (var c = 0; c < 100; c++)
                sb.Append(contents[r, c].Grapheme);
            sb.AppendLine();
        }
        var screen = sb.ToString();

        Assert.Contains("Current bid: £410 (Alice)", screen);
        Assert.Contains("Bid £440", screen);
        Assert.Contains("+£40 / +10% vs face", screen);
    }

    [Fact]
    public void PersistentAuctionDialog_DefaultsToWithdrawThenSwitchesToBid()
    {
        var scenario = TuiScenarios.TryCreate("auction")!;
        var aliceId = scenario.View.Players.First(p => p.Name == "Alice").Id;
        var initialBid = scenario.Actions.OfType<GameAction.PlaceBid>().First();

        var (dialog, update) = TuiDialogs.CreatePersistentAuctionDialog(
            scenario.View, initialBid, scenario.Actions, _ => { }, defaultToWithdraw: true);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var sbBefore = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < 30; r++)
        {
            for (var c = 0; c < 100; c++)
                sbBefore.Append(contents[r, c].Grapheme);
            sbBefore.AppendLine();
        }
        Assert.Contains("⟦► Pass ◄⟧", sbBefore.ToString());

        var nextBid = new GameAction.PlaceBid(39, 370, HighBid: 340, HighBidderId: aliceId);
        update(scenario.View, nextBid, [nextBid, new GameAction.PassAuction(39)], _ => { });
        app.LayoutAndDraw(true);

        var sbAfter = new StringBuilder();
        var contentsAfter = app.Driver.Contents!;
        for (var r = 0; r < 30; r++)
        {
            for (var c = 0; c < 100; c++)
                sbAfter.Append(contentsAfter[r, c].Grapheme);
            sbAfter.AppendLine();
        }
        Assert.Contains("► Bid £370 ◄", sbAfter.ToString());
    }

    [Fact]
    public void ProposeTradeWizard_EscStepsBackFromRequestToOffer()
    {
        var scenario = TuiScenarios.TryCreate("propose-trade")!;
        GameAction? result = null;
        var (dialog, _) = TuiDialogs.CreateActionDialog(
            "Propose Trade with Alice",
            "Build your trade offer:",
            scenario.View,
            scenario.Actions,
            a => result = a);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Partner -> Offer -> Request
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.LayoutAndDraw(true);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.LayoutAndDraw(true);

        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Esc);
        app.LayoutAndDraw(true);

        var sb = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < 30; r++)
        {
            for (var c = 0; c < 100; c++)
                sb.Append(contents[r, c].Grapheme);
            sb.AppendLine();
        }
        var screen = sb.ToString();

        Assert.Null(result);
        Assert.Contains("Select properties to offer:", screen);
    }

    [Fact]
    public void ProposeTradeWizard_RejectsEmptyTwoSidedDealOnCashStep()
    {
        var scenario = TuiScenarios.TryCreate("propose-trade")!;
        GameAction? result = null;
        var (dialog, _) = TuiDialogs.CreateActionDialog(
            "Propose Trade with Alice",
            "Build your trade offer:",
            scenario.View,
            scenario.Actions,
            a => result = a);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Partner -> Offer -> Request -> Cash -> try advancing with nothing selected and £0 cash
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        // Partner -> Offer -> Request
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.LayoutAndDraw(true);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.LayoutAndDraw(true);

        var sb = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < 30; r++)
        {
            for (var c = 0; c < 100; c++)
                sb.Append(contents[r, c].Grapheme);
            sb.AppendLine();
        }
        var screen = sb.ToString();

        Assert.Null(result);
        Assert.Contains("Offer at least one property or some cash", screen);
    }

    [Fact]
    public void BuyPropertyDialog_ShowsMonopolyBadgeWhenCompletingStreet()
    {
        var tiles = UkEditionLoader.LoadBoard().Tiles;
        var bradId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(bradId, "Brad", "🎩", 1500, 3, false, 0, 0, false, [1], Type: AccountType.Player),
        };
        var props = tiles.Select(t => t.Position == 1
            ? new PropertySnapshot(1, bradId, 0, false)
            : new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var view = new GameView(1, bradId, tiles, players, props, 32, 12);

        IReadOnlyList<GameAction> actions =
        [
            new GameAction.BuyProperty(3),
            new GameAction.DeclineProperty(3),
        ];

        var (dialog, _) = TuiDialogs.CreateActionDialog("Buy Property", "", view, actions, _ => { });
        var screen = RenderDialogHeadless(dialog, cols: 90, rows: 30);

        Assert.Contains("Completes your", screen);
        Assert.Contains("Brown", screen);
        Assert.Contains("monopoly", screen);
    }

    [Fact]
    public void TurnDialog_ShowsCashWorthActionsAndEndTurn()
    {
        var view = CreateView(cash: 900);
        IReadOnlyList<GameAction> actions =
        [
            new GameAction.BuildHouse(1),
            new GameAction.MortgageProperty(3),
            new GameAction.EndTurnManagement(),
        ];

        var (dialog, _) = TuiDialogs.CreateActionDialog("Your Turn", "", view, actions, _ => { });
        var screen = RenderDialogHeadless(dialog, cols: 90, rows: 30);

        Assert.Contains("Your Turn — Alice", screen);
        Assert.Contains("Cash: £900", screen);
        Assert.Contains("Worth:", screen);
        Assert.Contains("Build on Old Kent Road", screen);
        Assert.Contains("Mortgage Whitechapel Road", screen);
        Assert.Contains("End Turn", screen);
    }

    [Fact]
    public void ProposeTradeWizard_StartsOnPartnerStepWhenMultipleOpponents()
    {
        var tiles = CreateView(cash: 900).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var aliceId = new AccountId(Guid.NewGuid());
        var charlieId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 1500, 0, false, 0, 0, false, [1], Type: AccountType.Player),
            new(aliceId, "Alice", "🚗", 1200, 1, false, 0, 0, false, [6], Type: AccountType.Player),
            new(charlieId, "Charlie", "🐕", 950, 5, false, 0, 0, false, [8], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position switch
        {
            1 => meId,
            6 => aliceId,
            8 => charlieId,
            _ => null,
        }, 0, false)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);
        var actions = new List<GameAction>
        {
            new GameAction.ProposeTrade(aliceId, 0, 0, [], []),
            new GameAction.EndTurnManagement(),
        };

        var (dialog, _) = TuiDialogs.CreateActionDialog("Your Turn", "", view, actions, _ => { });
        var screen = RenderDialogHeadless(dialog, cols: 90, rows: 30);

        Assert.Contains("Choose Partner", screen);
        Assert.Contains("Alice", screen);
        Assert.Contains("Charlie", screen);
    }

    [Fact]
    public void ProposeTradeDialog_ShowsRejectionBannerAndPrepopulatedTotal()
    {
        var tiles = CreateView(cash: 900).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var dianaId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 1500, 0, false, 0, 0, false, [1, 3], Type: AccountType.Player),
            new(dianaId, "Diana", "🚢", 1200, 1, false, 0, 0, false, [6], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position switch
        {
            1 or 3 => meId,
            6 => dianaId,
            _ => null,
        }, 0, false)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);
        var seed = new GameAction.ProposeTrade(dianaId, OfferedCash: 40, RequestedCash: 0, OfferedPositions: [1], RequestedPositions: [6]);
        IReadOnlyList<GameAction> actions = [seed, new GameAction.EndTurnManagement()];

        var (dialog, _) = TuiDialogs.CreateProposeTradeDialog(
            view, seed, actions, _ => { }, rejectionMessage: "Diana rejected your offer.");
        var screen = RenderDialogHeadless(dialog, cols: 90, rows: 30);

        Assert.Contains("Diana rejected your offer.", screen);
        Assert.Contains("Opponent", screen);
        Assert.Contains("Total: £100 paid vs £100 received (+£0 / +0% to you)", screen);
    }

    [Fact]
    public void ProposeTradeConfirm_DoesNotShowLightBlueMonopolyForBothPlayersWhenSwapped()
    {
        var tiles = CreateView(cash: 900).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var aliceId = new AccountId(Guid.NewGuid());
        // LightBlue positions: 6 (Angel), 8 (Euston), 9 (Pentonville)
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 1500, 0, false, 0, 0, false, [8, 9], Type: AccountType.Player),
            new(aliceId, "Alice", "🚗", 1500, 1, false, 0, 0, false, [6], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position switch
        {
            8 or 9 => meId,
            6 => aliceId,
            _ => null,
        }, 0, false)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);
        // Swap all 3 LightBlue tiles: Brad gives [8, 9], gets [6] => Alice gets monopoly, Brad does NOT
        var seed = new GameAction.ProposeTrade(aliceId, OfferedCash: 0, RequestedCash: 0, OfferedPositions: [8, 9], RequestedPositions: [6]);
        IReadOnlyList<GameAction> actions = [seed, new GameAction.EndTurnManagement()];

        var (dialog, _) = TuiDialogs.CreateProposeTradeDialog(
            view, seed, actions, _ => { }, rejectionMessage: "Alice rejected your offer.");

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter); // Cash -> Confirm
        app.LayoutAndDraw(true);

        var sb = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < 30; r++)
        {
            for (var c = 0; c < 100; c++)
                sb.Append(contents[r, c].Grapheme);
            sb.AppendLine();
        }
        var screen = sb.ToString();

        Assert.DoesNotContain("Gives Alice the", screen);
        Assert.DoesNotContain("Completes your", screen);
    }

    [Fact]
    public void ProposeTradeOpponentStep_ShowsDisabledBackButton()
    {
        var tiles = CreateView(cash: 900).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var aliceId = new AccountId(Guid.NewGuid());
        var bobId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 1500, 0, false, 0, 0, false, [], Type: AccountType.Player),
            new(aliceId, "Alice", "🚗", 1500, 1, false, 0, 0, false, [6], Type: AccountType.Player),
            new(bobId, "Bob", "🚢", 1500, 2, false, 0, 0, false, [8], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position switch
        {
            6 => aliceId,
            8 => bobId,
            _ => null,
        }, 0, false)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);
        var seed = new GameAction.ProposeTrade(aliceId, 0, 0, [], []);
        IReadOnlyList<GameAction> actions = [seed, new GameAction.EndTurnManagement()];

        var (dialog, _) = TuiDialogs.CreateProposeTradeDialog(view, seed, actions, _ => { });
        var backBtn = dialog.Buttons.Single(b => b.Text == "Back");

        Assert.True(backBtn.Visible);
        Assert.False(backBtn.Enabled);
    }

    [Fact]
    public void UnmortgageDialog_ShowsCantAffordAndIgnoresEnterWhenOverBudget()
    {
        var tiles = CreateView(cash: 200).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 200, 0, false, 0, 0, false, [1, 5, 37], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position is 1 or 5 or 37 ? meId : null, 0, t.Position is 1 or 5 or 37)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);
        var actions = new List<GameAction.UnmortgageProperty> { new(1), new(5), new(37) };
        GameAction? chosen = null;

        var dialog = TuiDialogs.CreateUnmortgageDialog(view, actions, a => chosen = a);
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Select all 3 (total £336 > £200 cash)
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Space);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Tab);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Space);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Tab);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Space);
        app.LayoutAndDraw(true);

        // Pressing Enter must NOT submit or close
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.LayoutAndDraw(true);

        var sb = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < 30; r++)
        {
            for (var c = 0; c < 100; c++)
                sb.Append(contents[r, c].Grapheme);
            sb.AppendLine();
        }
        var screen = sb.ToString();

        Assert.Null(chosen);
        Assert.Contains("Can't afford", screen);
        Assert.True(dialog.IsRunning);
    }

    [Fact]
    public void ProposeTradeWizard_EnterAdvancesWhenNoPropertiesToOffer()
    {
        var tiles = CreateView(cash: 900).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var aliceId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 1500, 0, false, 0, 0, false, [], Type: AccountType.Player),
            new(aliceId, "Alice", "🚗", 1500, 1, false, 0, 0, false, [6], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position == 6 ? aliceId : null, 0, false)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);
        var seed = new GameAction.ProposeTrade(aliceId, 0, 0, [], []);
        IReadOnlyList<GameAction> actions = [seed, new GameAction.EndTurnManagement()];
        GameAction? chosen = null;

        var (dialog, _) = TuiDialogs.CreateProposeTradeDialog(view, seed, actions, a => chosen = a);
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // No properties to offer — Enter should advance to Request, NOT close the dialog
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.LayoutAndDraw(true);

        var sb = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < 30; r++)
        {
            for (var c = 0; c < 100; c++)
                sb.Append(contents[r, c].Grapheme);
            sb.AppendLine();
        }
        var screen = sb.ToString();

        Assert.Null(chosen);
        Assert.True(dialog.IsRunning);
        Assert.Contains("Select properties to request from Alice:", screen);
    }

    [Fact]
    public void ProposeTradeWizard_EscOnFirstStepDoesNotEmitEndTurnManagement()
    {
        var tiles = CreateView(cash: 900).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var aliceId = new AccountId(Guid.NewGuid());
        var bobId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 1500, 0, false, 0, 0, false, [1], Type: AccountType.Player),
            new(aliceId, "Alice", "🚗", 1500, 1, false, 0, 0, false, [6], Type: AccountType.Player),
            new(bobId, "Bob", "🐕", 1500, 2, false, 0, 0, false, [8], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position switch
        {
            1 => meId,
            6 => aliceId,
            8 => bobId,
            _ => null,
        }, 0, false)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);
        var seed = new GameAction.ProposeTrade(aliceId, 0, 0, [], []);
        IReadOnlyList<GameAction> actions = [seed, new GameAction.EndTurnManagement()];
        GameAction? chosen = null;

        var (dialog, _) = TuiDialogs.CreateProposeTradeDialog(view, seed, actions, a => chosen = a);
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Esc on Opponent step must cancel the wizard without emitting EndTurnManagement
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Esc);
        app.LayoutAndDraw(true);

        Assert.Null(chosen);
    }

    [Theory]
    [InlineData(0, true, true, "Brad -> Go (+£400)")]
    [InlineData(0, true, false, "Brad -> Go (+£200)")]
    [InlineData(1, true, true, "Brad -> Old Kent Road (+£200 passed GO)")]
    [InlineData(3, false, true, "Brad -> Whitechapel Road")]
    public void FormatEvent_PlayerMoved_ShowsGoBonusAndReason(int toPos, bool passedGo, bool doubleGo, string expected)
    {
        var tiles = CreateView(cash: 900).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 1500, toPos, false, 0, 0, false, [], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);

        var (line, _) = TuiGameRenderer.FormatEvent(
            new GameEvent.PlayerMoved(meId, 38, toPos, passedGo),
            view,
            goSalary: 200,
            doubleGoOnLanding: doubleGo);

        Assert.Equal(expected, line);
    }

    [Fact]
    public void TurnBarDialogs_EscNeverEmitsChosenAction()
    {
        var tiles = CreateView(cash: 900).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 900, 0, false, 0, 0, false, [1, 3, 5], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position is 1 or 3 or 5 ? meId : null, 0, t.Position == 5)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);

        GameAction? chosen = null;
        var dialogs = new Dialog[]
        {
            TuiDialogs.CreateActionPickerDialog("Sell House", view, [new GameAction.SellHouse(1)], a => chosen = a),
            TuiDialogs.CreateBuildHousesDialog(view, [new GameAction.BuildHouse(1), new GameAction.BuildHouse(3)], a => chosen = a),
            TuiDialogs.CreateMortgageDialog(view, [new GameAction.MortgageProperty(1), new GameAction.MortgageProperty(3)], a => chosen = a),
            TuiDialogs.CreateUnmortgageDialog(view, [new GameAction.UnmortgageProperty(5)], a => chosen = a),
        };

        foreach (var dlg in dialogs)
        {
            chosen = null;
            using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
            app.Begin(dlg);
            app.Driver!.SetScreenSize(100, 30);
            app.LayoutAndDraw(true);
            app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Esc);
            app.LayoutAndDraw(true);
            Assert.Null(chosen);
        }
    }

    [Fact]
    public void FormatEvent_AuctionEvents_NarrateStartWinnerAndNoSale()
    {
        var tiles = CreateView(cash: 900).Tiles;
        var winnerId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(winnerId, "Diana", "🚢", 1200, 0, false, 0, 0, false, [], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var view = new GameView(1, winnerId, tiles, players, props, 32, 12);

        Assert.Equal("Auction started for Park Lane", TuiGameRenderer.FormatEvent(new GameEvent.AuctionStarted(37, "Park Lane"), view).Line);
        Assert.Equal("Diana won Park Lane at auction (£340)", TuiGameRenderer.FormatEvent(new GameEvent.AuctionWon(winnerId, 37, "Park Lane", 340), view).Line);
        Assert.Equal("Auction for Park Lane ended — all withdrew", TuiGameRenderer.FormatEvent(new GameEvent.AuctionNoSale(37, "Park Lane"), view).Line);
    }

    [Fact]
    public void FormatEvent_TradeAccepted_ShowsExchangedPropertiesAndCash()
    {
        var tiles = CreateView(cash: 900).Tiles;
        var bradId = new AccountId(Guid.NewGuid());
        var charlieId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(bradId, "Brad", "🎩", 1200, 0, false, 0, 0, false, [], Type: AccountType.Player),
            new(charlieId, "Charlie", "🐕", 1200, 0, false, 0, 0, false, [], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var view = new GameView(1, bradId, tiles, players, props, 32, 12);

        var line = TuiGameRenderer.FormatEvent(
            new GameEvent.TradeAccepted(bradId, charlieId, OfferedCash: 40, RequestedCash: 0, OfferedPositions: [1], RequestedPositions: [6]),
            view).Line;

        Assert.Equal("Brad traded with Charlie: Old Kent Road, £40 ↔ The Angel Islington", line);
    }

    [Theory]
    [InlineData(true, "Alice CommunityChest: Advance to Go (Collect £400).")]
    [InlineData(false, "Alice CommunityChest: Advance to Go (Collect £200).")]
    public void FormatEvent_AdvanceToGoCard_ReflectsDoubleGoOnLanding(bool doubleGo, string expected)
    {
        var tiles = CreateView(cash: 900).Tiles;
        var aliceId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(aliceId, "Alice", "🚗", 1500, 2, false, 0, 0, false, [], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var view = new GameView(1, aliceId, tiles, players, props, 32, 12);

        var line = TuiGameRenderer.FormatEvent(
            new GameEvent.CardDrawn(aliceId, DeckType.CommunityChest, "Advance to Go (Collect £200)."),
            view,
            goSalary: 200,
            doubleGoOnLanding: doubleGo).Line;

        Assert.Equal(expected, line);
    }

    [Fact]
    public void UnmortgageDialog_ConfirmReturnsAllSelectedPropertiesInBatch()
    {
        var tiles = CreateView(cash: 900).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 900, 0, false, 0, 0, false, [1, 5, 37], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position is 1 or 5 or 37 ? meId : null, 0, t.Position is 1 or 5 or 37)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);
        var actions = new List<GameAction.UnmortgageProperty> { new(1), new(5), new(37) };
        IReadOnlyList<GameAction>? batch = null;

        var dialog = TuiDialogs.CreateUnmortgageDialog(view, actions, _ => { }, onBatchSelected: b => batch = b);
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Select Old Kent Rd (1) and King's Cross (5)
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Space);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Tab);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Space);
        app.LayoutAndDraw(true);

        // Tab to Confirm and press Enter
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Tab);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Tab);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Tab);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.LayoutAndDraw(true);

        Assert.NotNull(batch);
        Assert.Equal([new GameAction.UnmortgageProperty(1), new GameAction.UnmortgageProperty(5)], batch);
    }

    [Fact]
    public void BuildHousesDialog_IncludesAllStreetSiblingsEvenWithExistingHouses()
    {
        var tiles = CreateView(cash: 900).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 1500, 0, false, 0, 0, false, [6, 8, 9], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position is 6 or 8 or 9 ? meId : null, t.Position == 6 ? 1 : 0, false)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);
        // Engine only offers positions 8 & 9 since 6 already has 1 house
        var actions = new List<GameAction.BuildHouse> { new(8), new(9) };

        var dialog = TuiDialogs.CreateBuildHousesDialog(view, actions, _ => { });
        var screen = RenderDialogHeadless(dialog, cols: 90, rows: 30);

        Assert.Contains("The Angel Islington", screen);
        Assert.Contains("Euston Road", screen);
        Assert.Contains("Pentonville Road", screen);
    }

    [Fact]
    public void BuildHousesDialog_RespectsBankHouseAndHotelInventory()
    {
        var tiles = CreateView(cash: 5000).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 5000, 0, false, 0, 0, false, [6, 8, 9], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position is 6 or 8 or 9 ? meId : null, t.Position is 6 or 8 or 9 ? 4 : 0, false)).ToList();
        // Bank has 0 houses and only 1 hotel left!
        var view = new GameView(1, meId, tiles, players, props, 0, 1);
        var actions = new List<GameAction.BuildHouse> { new(6), new(8), new(9) };
        IReadOnlyList<GameAction>? batch = null;

        var dialog = TuiDialogs.CreateBuildHousesDialog(view, actions, _ => { }, onBatchSelected: b => batch = b);
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Try pressing Right 3 times (should only be allowed to buy 1 hotel, not 3!)
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorRight);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorRight);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorRight);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.LayoutAndDraw(true);

        Assert.NotNull(batch);
        Assert.Single(batch);
    }

    [Fact]
    public void BuildHousesDialog_DoesNotAllowDowngradingHotelWhenBankLacksHouses()
    {
        var tiles = CreateView(cash: 5000).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 5000, 0, false, 0, 0, false, [1, 3, 6, 8, 9], Type: AccountType.Player),
        };
        // Brown (1,3) at 0 houses; Light Blue (6) at 0, (8,9) at 4.
        // Bank has 4 houses and 1 hotel.
        var props = tiles.Select(t => new PropertySnapshot(
            t.Position,
            t.Position is 1 or 3 or 6 or 8 or 9 ? meId : null,
            t.Position is 8 or 9 ? 4 : 0,
            false)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 4, 1);
        var actions = new List<GameAction.BuildHouse> { new(1), new(3), new(6), new(8), new(9) };

        var dialog = TuiDialogs.CreateBuildHousesDialog(view, actions, _ => { });
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Row order: 1 (0), 3 (1), 6 (2), 8 (3), 9 (4). Move down to 6.
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorDown);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorDown);
        // Build 6 from 0 -> 4 houses (Bank: 0 houses, 1 hotel) then -> [H] (Bank: 4 houses, 0 hotels).
        for (var i = 0; i < 5; i++)
            app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorRight);

        // Move up to Brown (1) and build 1 house (Bank: 3 houses, 0 hotels).
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorUp);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorUp);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorRight);

        // Move back down to Light Blue (6) and try to downgrade [H] -> [4/5] (needs 4 houses; Bank only has 3).
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorDown);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorDown);
        app.Keyboard.RaiseKeyDownEvent(Terminal.Gui.Input.Key.CursorLeft);
        app.LayoutAndDraw(true);

        var screen = app.Driver!.ToString();
        Assert.DoesNotContain("⌂-", screen);
        Assert.Contains("Bank remaining: ⌂3 houses, ⌂0 hotels", screen);
    }

    [Fact]
    public void BuildHousesAndSellPicker_RenderHouseIconWithShims()
    {
        var tiles = CreateView(cash: 5000).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 5000, 0, false, 0, 0, false, [6, 8, 9], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(
            t.Position,
            t.Position is 6 or 8 or 9 ? meId : null,
            t.Position is 6 or 8 or 9 ? 1 : 0,
            false)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 29, 12);

        var buildDialog = TuiDialogs.CreateBuildHousesDialog(
            view,
            [new GameAction.BuildHouse(6), new GameAction.BuildHouse(8), new GameAction.BuildHouse(9)],
            _ => { });
        var buildScreen = RenderDialogHeadless(buildDialog, cols: 90, rows: 30);
        Assert.Contains("Build ⌂", buildScreen);

        var sellDialog = TuiDialogs.CreateActionPickerDialog(
            "Sell House",
            view,
            [new GameAction.SellHouse(6), new GameAction.SellHouse(8), new GameAction.SellHouse(9)],
            _ => { });
        var sellScreen = RenderDialogHeadless(sellDialog, cols: 90, rows: 30);
        Assert.Contains("⌂", sellScreen);
    }

    [Fact]
    public void PropertySelectionDialogs_HaveExactlyOneCheckboxPerRow()
    {
        var tiles = CreateView(cash: 5000).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 5000, 0, false, 0, 0, false, [1, 6], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(
            t.Position,
            t.Position is 1 or 6 ? meId : null,
            0,
            t.Position == 1)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);

        var unmortgageDlg = TuiDialogs.CreateUnmortgageDialog(view, [new GameAction.UnmortgageProperty(1)], _ => { });
        Assert.DoesNotContain("[ ] [ ]", RenderDialogHeadless(unmortgageDlg, cols: 90, rows: 30));

        var mortgageDlg = TuiDialogs.CreateMortgageDialog(view, [new GameAction.MortgageProperty(6)], _ => { });
        Assert.DoesNotContain("[ ] [ ]", RenderDialogHeadless(mortgageDlg, cols: 90, rows: 30));

        var buildDlg = TuiDialogs.CreateBuildHousesDialog(view, [new GameAction.BuildHouse(6)], _ => { });
        Assert.DoesNotContain("[ ] [ ]", RenderDialogHeadless(buildDlg, cols: 90, rows: 30));

        var (raiseDlg, _) = TuiDialogs.CreateRaiseFundsDialog(view, [new GameAction.MortgageProperty(6), new GameAction.DeclareBankruptcy()], _ => { });
        Assert.DoesNotContain("[ ] [ ]", RenderDialogHeadless(raiseDlg, cols: 90, rows: 30));
    }

    [Fact]
    public void RaiseFundsDialog_WorksWithoutDeclareBankruptcyAction()
    {
        var tiles = CreateView(cash: 5000).Tiles;
        var meId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(meId, "Brad", "🎩", 5000, 0, false, 0, 0, false, [6], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position == 6 ? meId : null, 0, false)).ToList();
        var view = new GameView(1, meId, tiles, players, props, 32, 12);

        var (dlg, _) = TuiDialogs.CreateRaiseFundsDialog(view, [new GameAction.MortgageProperty(6)], _ => { });
        var screen = RenderDialogHeadless(dlg, cols: 90, rows: 30);

        Assert.DoesNotContain("Bankrupt", screen);
        Assert.Contains("Confirm", screen);
    }

    [Fact]
    public void NewGameDialog_PreservesRegisteredNamesWithoutPaddingPlaceholders()
    {
        TuiDialogs.GameSettings? saved = null;
        var initial = new TuiDialogs.GameSettings(
            HumanPlayers: 1,
            BotPlayers: 4,
            FreeParkingPot: true,
            AuctionOnDecline: true,
            DoubleGoOnLanding: true,
            RenderDelayMs: 150,
            HumanNames: ["Brad"]);

        var dialog = TuiDialogs.CreateNewGameDialog(initial, _ => { }, onSave: s => saved = s);
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dialog);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var saveBtn = dialog.Buttons.First(b => b.Text.Contains("Save"));
        saveBtn.NewKeyDownEvent(Terminal.Gui.Input.Key.Enter);
        app.LayoutAndDraw(true);

        Assert.NotNull(saved);
        Assert.NotNull(saved.HumanNames);
        Assert.Equal(["Brad"], saved.HumanNames);
    }

    [Fact]
    public void GetPitBounds_MatchesSymmetricPadding()
    {
        var (pitStart, pitEnd) = MonopolyTuiApp.GetPitBounds(40);
        Assert.Equal(40, pitStart);
        Assert.Equal(111, pitEnd);
    }

    [Theory]
    [InlineData(false, 2, 3, "Brad rolled 2+3")]
    [InlineData(false, 4, 4, "Brad rolled 4+4 (double)")]
    [InlineData(true, 2, 3, "Brad rolled 2+3 (still in Jail)")]
    [InlineData(true, 4, 4, "Brad rolled 4+4 (double, jailbreak!)")]
    public void DiceRolled_FormatsJailAndDoubleMessages(bool inJail, int d1, int d2, string expected)
    {
        var tiles = CreateView(cash: 1500).Tiles;
        var id = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(id, "Brad", "🎩", 1500, inJail ? 10 : 0, inJail, inJail ? 1 : 0, 0, false, [], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var view = new GameView(1, id, tiles, players, props, 32, 12);

        var (line, _) = TuiGameRenderer.FormatEvent(new GameEvent.DiceRolled(id, d1, d2, d1 == d2), view);

        Assert.Equal(expected, line);
    }

    [Fact]
    public async Task ChooseActionAsync_CancelsPromptlyWhenTokenCanceled()
    {
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        var host = new MonopolyTuiApp();
        var persona = new HumanTuiPersona(app, "Brad", "🎩", host);
        var view = CreateView(cash: 1500);
        IReadOnlyList<GameAction> actions =
        [
            new GameAction.EndTurnManagement(),
            new GameAction.ProposeTrade(view.CurrentPlayerId, 0, 0, [], []),
        ];

        using var cts = new CancellationTokenSource();
        var task = persona.ChooseActionAsync(view, actions, cts.Token);
        cts.Cancel();

        var completed = await Task.WhenAny(task, Task.Delay(500));
        Assert.Same(task, completed);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await task);
    }

    [Fact]
    public void BoardView_Reset_ClearsEventsAndDice()
    {
        var board = new BoardView { Width = 130, Height = 40 };
        var win = new Window { Width = 130, Height = 40 };
        win.Add(board);
        var view = CreateView(cash: 1500);
        board.UpdateState(view, "Brad rolled 6+2", (6, 2, false, "Brad"));

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(win);
        app.Driver!.SetScreenSize(130, 40);
        app.LayoutAndDraw(true);
        Assert.Contains("Brad rolled 6+2", app.Driver.ToString());

        board.Reset();
        app.LayoutAndDraw(true);
        Assert.DoesNotContain("Brad rolled 6+2", app.Driver.ToString());
    }

    [Fact]
    public void BoardView_TaxAmounts_AreCenteredInTile()
    {
        var board = new BoardView { Width = 130, Height = 40 };
        var win = new Window { Width = 130, Height = 40 };
        win.Add(board);
        board.UpdateState(CreateView(cash: 1500), null, null);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(win);
        app.Driver!.SetScreenSize(130, 40);
        app.LayoutAndDraw(true);

        var rendered = app.Driver.ToString()!;
        Assert.Contains("│   £200   │", rendered);
        Assert.Contains("│   £100   │", rendered);
    }
}
