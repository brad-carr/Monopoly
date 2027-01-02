using System.Text;
using Monopoly.Core.Data;
using Monopoly.Core.Model;
using Monopoly.Tui;
using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.ViewBase;
using Xunit;

namespace Monopoly.Tui.Tests;

public sealed class BoardViewTests
{
    private static string RenderHeadless(BoardView boardView, int cols = 130, int rows = 50)
    {
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);

        var window = new Terminal.Gui.Views.Window
        {
            X = 0,
            Y = 0,
            Width = cols,
            Height = rows,
        };
        boardView.X = 0;
        boardView.Y = 0;
        boardView.Width = Dim.Fill();
        boardView.Height = Dim.Fill();
        window.Add(boardView);

        app.Begin(window);
        app.Driver!.SetScreenSize(cols, rows);
        window.Layout();
        window.Draw();

        var sb = new StringBuilder();
        var contents = app.Driver.Contents!;
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                sb.Append(contents[r, c].Grapheme);
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static GameView CreateSampleGameView()
    {
        var board = UkEditionLoader.LoadBoard();
        var tiles = board.Tiles;
        var bankId = new AccountId(Guid.NewGuid());
        var fpId = new AccountId(Guid.NewGuid());
        var aliceId = new AccountId(Guid.NewGuid());
        var bobId = new AccountId(Guid.NewGuid());

        var players = new List<AccountSnapshot>
        {
            new(bankId, "Bank", "", 15000, 0, false, 0, 0, false, [], Type: AccountType.Bank),
            new(fpId, "FreeParking", "", 250, 0, false, 0, 0, false, [], Type: AccountType.FreeParking),
            new(aliceId, "Alice", "🎩", 1200, 1, false, 0, 0, false, [1, 3], Type: AccountType.Player),
            new(bobId, "Bob", "🚗", 850, 10, true, 1, 0, false, [39], Type: AccountType.Player),
        };

        var properties = tiles.Select(t => t.Position switch
        {
            1 => new PropertySnapshot(1, aliceId, 2, false),
            3 => new PropertySnapshot(3, aliceId, 0, true),
            39 => new PropertySnapshot(39, bobId, 5, false),
            _ => new PropertySnapshot(t.Position, null, 0, false),
        }).ToList();

        return new GameView(
            TurnNumber: 12,
            CurrentPlayerId: aliceId,
            Tiles: tiles,
            Players: players,
            Properties: properties,
            AvailableHouses: 30,
            AvailableHotels: 11);
    }

    [Fact]
    public void EmptyState_ShowsWaitingMessage()
    {
        var board = new BoardView();
        var screen = RenderHeadless(board);

        Assert.Contains("Waiting for game start...", screen);
    }

    [Fact]
    public void LiveState_MarksLocalPlayerWithMeSuffix()
    {
        var view = CreateSampleGameView();
        var alice = view.Players.First(p => p.Name == "Alice");
        var prev = BoardView.LocalPlayerId;
        try
        {
            BoardView.LocalPlayerId = alice.Id;
            var board = new BoardView();
            board.UpdateState(view, eventLine: null, dice: null);
            var screen = RenderHeadless(board);

            Assert.Contains("Alice (me)", screen);
            Assert.DoesNotContain("Bob (me)", screen);
        }
        finally
        {
            BoardView.LocalPlayerId = prev;
        }
    }

    [Fact]
    public void LiveState_RendersBotSuffixInScoreboard()
    {
        var view = CreateSampleGameView();
        var updatedPlayers = view.Players
            .Select(p => p.Name == "Bob" ? p with { Name = "Bob 🤖" } : p)
            .ToList();
        var botView = view with { Players = updatedPlayers };

        var board = new BoardView();
        board.UpdateState(botView, eventLine: "Bob left — replaced by bot", dice: null);
        var screen = RenderHeadless(board);

        Assert.Contains("Bob      🤖", screen);
        Assert.Contains("Bob left — replaced by bot", screen);
    }

    [Theory]
    [InlineData(1, "┃❶    ?    ┃")]
    [InlineData(2, "┃❶ ❷  ?    ┃")]
    [InlineData(3, "┃❶ ❷  ?❸   ┃")]
    [InlineData(4, "┃❶ ❷  ?❸ ❹ ┃")]
    [InlineData(5, "┃❶ ❷ ❸ ❹ ❺ ┃")]
    public void ChanceTile_VisitorPills_MatchCompactLayout(int count, string expectedRow)
    {
        var boardData = UkEditionLoader.LoadBoard();
        var tiles = boardData.Tiles;
        var players = new List<AccountSnapshot>
        {
            new(AccountId.Bank, "Bank", "", 15000, 0, false, 0, 0, false, [], Type: AccountType.Bank),
            new(AccountId.FreeParking, "FreeParking", "", 0, 0, false, 0, 0, false, [], Type: AccountType.FreeParking),
        };
        for (var i = 0; i < count; i++)
        {
            players.Add(new(new AccountId(Guid.NewGuid()), $"P{i + 1}", "", 1500, 22, false, 0, 0, false, [], Type: AccountType.Player));
        }

        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var view = new GameView(1, players[2].Id, tiles, players, props, 32, 12);

        var board = new BoardView();
        board.UpdateState(view, eventLine: null, dice: null);
        var screen = RenderHeadless(board);

        Assert.Contains(expectedRow, screen);
    }

    [Fact]
    public void LiveState_RendersBoardScoreboardDiceAndEvents()
    {
        var board = new BoardView();
        board.UpdateState(
            CreateSampleGameView(),
            eventLine: "Alice built on Old Kent Road",
            dice: (4, 3, false, "Alice"));

        var screen = RenderHeadless(board, cols: 130, rows: 50);

        Assert.Contains("MONOPOLY - UK Edition", screen);
        Assert.Contains("Turn 12", screen);
        Assert.Contains("Free Parking: £250", screen);
        Assert.Contains("Alice", screen);
        Assert.Contains("Bob", screen);
        Assert.Contains("J¹", screen);
        Assert.Contains("Old Kent", screen);
        Assert.Contains("Mayfair", screen);
        Assert.Contains("Alice rolled 7", screen);
        Assert.Contains("Alice built on Old Kent Road", screen);
        Assert.Contains("❶ Visitor", screen);
    }

    [Theory]
    [InlineData(130, 48)]
    [InlineData(130, 60)]
    public void ResizeReflow_RendersWithoutThrowing(int cols, int rows)
    {
        var board = new BoardView();
        board.UpdateState(CreateSampleGameView(), eventLine: "Turn started", dice: (6, 6, true, "Bob"));

        var screen = RenderHeadless(board, cols, rows);

        Assert.Contains("FREE PRK", screen);
        Assert.Contains("GO +£200", screen);
    }

    [Fact]
    public void TallMode_DoesNotDuplicateOwnerPills()
    {
        var board = new BoardView();
        board.UpdateState(CreateSampleGameView(), eventLine: null, dice: null);

        var screen = RenderHeadless(board, cols: 130, rows: 60);

        // Alice owns 2 tiles (Old Kent, Whitechpl) + 1 legend occurrence of ① = 3 total
        var aliceOwnerCount = screen.Count(c => c == '①');
        // Bob owns 1 tile (Mayfair) = 1 total
        var bobOwnerCount = screen.Count(c => c == '②');

        Assert.Equal(3, aliceOwnerCount);
        Assert.Equal(1, bobOwnerCount);
    }

    [Fact]
    public void CellContent_SeparatesOwnerPillFromBuildingsAndMortgage()
    {
        var board = new BoardView();
        board.UpdateState(CreateSampleGameView(), eventLine: null, dice: null);

        var screen = RenderHeadless(board, cols: 130, rows: 60);

        // Owner pill should never be jammed directly against ⌂ or M (causes half-size rendering)
        Assert.DoesNotContain("①⌂", screen);
        Assert.DoesNotContain("②⌂", screen);
        Assert.Contains("⌂1│", screen);
        Assert.DoesNotContain("M①", screen);
        Assert.DoesNotContain("M②", screen);
    }

    [Fact]
    public void Scoreboard_ShowsColorGroupAndBuildingColumns()
    {
        var board = new BoardView();
        board.UpdateState(CreateSampleGameView(), eventLine: null, dice: null);

        var screen = RenderHeadless(board, cols: 130, rows: 60);

        Assert.Contains("Brn", screen);
        Assert.Contains("LB", screen);
        Assert.Contains("Pnk", screen);
        Assert.Contains("Org", screen);
        Assert.Contains("Red", screen);
        Assert.Contains("Yel", screen);
        Assert.Contains("Grn", screen);
        Assert.Contains("DB", screen);
        Assert.Contains("2★", screen);
    }

    [Fact]
    public void MultipleVisitors_AreSeparatedBySpace()
    {
        var board = UkEditionLoader.LoadBoard();
        var tiles = board.Tiles;
        var bankId = new AccountId(Guid.NewGuid());
        var aliceId = new AccountId(Guid.NewGuid());
        var bobId = new AccountId(Guid.NewGuid());

        var players = new List<AccountSnapshot>
        {
            new(bankId, "Bank", "", 15000, 0, false, 0, 0, false, [], Type: AccountType.Bank),
            new(aliceId, "Alice", "🎩", 1200, 1, false, 0, 0, false, [], Type: AccountType.Player),
            new(bobId, "Bob", "🚗", 850, 1, false, 0, 0, false, [], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var view = new GameView(1, aliceId, tiles, players, props, 32, 12);

        var bv = new BoardView();
        bv.UpdateState(view, null, null);
        var screen = RenderHeadless(bv, cols: 130, rows: 60);

        Assert.DoesNotContain("❶❷", screen);
        Assert.Contains("❶ ❷", screen);
    }

    [Fact]
    public void OwnerPill_HasSpaceBeforeRightBorder()
    {
        var board = UkEditionLoader.LoadBoard();
        var tiles = board.Tiles;
        var bankId = new AccountId(Guid.NewGuid());
        var aliceId = new AccountId(Guid.NewGuid());

        var players = new List<AccountSnapshot>
        {
            new(bankId, "Bank", "", 15000, 0, false, 0, 0, false, [], Type: AccountType.Bank),
            new(aliceId, "Alice", "🎩", 1200, 0, false, 0, 0, false, [1], Type: AccountType.Player),
        };
        var props = tiles.Select(t => t.Position == 1
            ? new PropertySnapshot(1, aliceId, 0, false)
            : new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var view = new GameView(1, aliceId, tiles, players, props, 32, 12);

        var bv = new BoardView();
        bv.UpdateState(view, null, null);
        var screen = RenderHeadless(bv, cols: 130, rows: 60);

        Assert.DoesNotContain("①│", screen);
        Assert.DoesNotContain("①┃", screen);
        Assert.Contains("① ┃", screen);
    }

    [Fact]
    public void Scoreboard_ShowsBankLineAtBottomOfPlayers()
    {
        var board = new BoardView();
        board.UpdateState(CreateSampleGameView(), eventLine: null, dice: null);

        var screen = RenderHeadless(board, cols: 130, rows: 60);
        var lines = screen.Split('\n');

        var bobIdx = Array.FindIndex(lines, l => l.Contains("❷ Bob"));
        var bankIdx = Array.FindIndex(lines, l => l.Contains("Bank") && l.Contains("15000"));

        Assert.True(bobIdx >= 0, "Expected Bob row in scoreboard");
        Assert.True(bankIdx == bobIdx + 1, "Expected Bank line directly below last player row");
        Assert.Contains("30", lines[bankIdx]);
        Assert.Contains("11", lines[bankIdx]);
    }

    [Fact]
    public void Scoreboard_ShowsBankLineEvenWithoutBankAccount()
    {
        var board = UkEditionLoader.LoadBoard();
        var tiles = board.Tiles;
        var aliceId = new AccountId(Guid.NewGuid());
        var bobId = new AccountId(Guid.NewGuid());

        var players = new List<AccountSnapshot>
        {
            new(aliceId, "Alice", "🎩", 1200, 1, false, 0, 0, false, [1, 3], Type: AccountType.Player),
            new(bobId, "Bob", "🚗", 850, 10, true, 1, 0, false, [39], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var view = new GameView(12, aliceId, tiles, players, props, 30, 11);

        var bv = new BoardView();
        bv.UpdateState(view, null, null);
        var screen = RenderHeadless(bv, cols: 130, rows: 60);
        var lines = screen.Split('\n');

        var bobIdx = Array.FindIndex(lines, l => l.Contains("❷ Bob"));
        var bankIdx = Array.FindIndex(lines, l => l.Contains("Bank"));

        Assert.True(bobIdx >= 0, "Expected Bob row in scoreboard");
        Assert.True(bankIdx == bobIdx + 1, "Expected Bank line directly below last player row even without AccountType.Bank");
        Assert.Contains("30", lines[bankIdx]);
        Assert.Contains("11", lines[bankIdx]);
    }

    [Fact]
    public void StatsTableBottomY_GrowsWithPlayerCount()
    {
        var tiles = UkEditionLoader.LoadBoard().Tiles;
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();

        var p1 = new AccountId(Guid.NewGuid());
        var p2 = new AccountId(Guid.NewGuid());
        var p3 = new AccountId(Guid.NewGuid());
        var p4 = new AccountId(Guid.NewGuid());

        var view2 = new GameView(1, p1, tiles,
            [
                new(p1, "Alice", "🎩", 1500, 0, false, 0, 0, false, [], Type: AccountType.Player),
                new(p2, "Bob", "🚗", 1500, 0, false, 0, 0, false, [], Type: AccountType.Player),
            ], props, 32, 12);

        var view4 = new GameView(1, p1, tiles,
            [
                new(p1, "Alice", "🎩", 1500, 0, false, 0, 0, false, [], Type: AccountType.Player),
                new(p2, "Bob", "🚗", 1500, 0, false, 0, 0, false, [], Type: AccountType.Player),
                new(p3, "Charlie", "🐕", 1500, 0, false, 0, 0, false, [], Type: AccountType.Player),
                new(p4, "Diana", "🚢", 1500, 0, false, 0, 0, false, [], Type: AccountType.Player),
            ], props, 32, 12);

        var b2 = new BoardView();
        b2.UpdateState(view2, null, null);
        RenderHeadless(b2, cols: 130, rows: 60);

        var b4 = new BoardView();
        b4.UpdateState(view4, null, null);
        RenderHeadless(b4, cols: 130, rows: 60);

        Assert.Equal(b2.StatsTableBottomY + 2, b4.StatsTableBottomY);
    }

    [Fact]
    public void DimmedWithHighlights_RendersAndRestoresCleanly()
    {
        var board = new BoardView();
        board.UpdateState(CreateSampleGameView(), eventLine: null, dice: null);
        board.HighlightedPositions = new Dictionary<int, Terminal.Gui.Drawing.Color>
        {
            [8] = Terminal.Gui.Drawing.Color.BrightRed,
            [9] = Terminal.Gui.Drawing.Color.BrightGreen,
            [11] = Terminal.Gui.Drawing.Color.BrightRed,
            [12] = Terminal.Gui.Drawing.Color.BrightGreen,
        };
        board.IsDimmed = true;
        var dimmed = RenderHeadless(board, cols: 130, rows: 60);
        Assert.Contains("Euston Rd", dimmed);
        Assert.Contains("Pentnvl", dimmed);
        Assert.Contains("Pall Mall", dimmed);
        Assert.Contains("Electric", dimmed);

        board.HighlightedPositions = null;
        board.IsDimmed = false;
        var restored = RenderHeadless(board, cols: 130, rows: 60);
        Assert.Contains("MONOPOLY - UK Edition", restored);
    }

    [Fact]
    public void CurrentPlayerBorder_RemainsHeavyAndUsesMixedJunctionsWhenDimmed()
    {
        var tiles = CreateSampleGameView().Tiles;
        var aliceId = new AccountId(Guid.NewGuid());
        var bobId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(aliceId, "Alice", "🎩", 1500, 5, false, 0, 0, false, [], Type: AccountType.Player),
            new(bobId, "Bob", "🚗", 1500, 0, false, 0, 0, false, [], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var view = new GameView(1, aliceId, tiles, players, props, 32, 12);

        var board = new BoardView();
        board.UpdateState(view, eventLine: null, dice: null);
        board.IsDimmed = true;

        var screen = RenderHeadless(board, cols: 130, rows: 60);

        Assert.Contains("┲━━━━━━━━━━┱", screen);
        Assert.Contains("┺━━━━━━━━━━┹", screen);
        Assert.Contains("┃", screen);
    }

    [Theory]
    [InlineData(21, "╄━━━━━━━━━━┹")] // Strand (top-left inner ┼)
    [InlineData(19, "╅")]            // Vine St (top-left inner ┼)
    [InlineData(29, "┺━━━━━━━━━━╃")] // Piccadilly (top-right inner ┼)
    [InlineData(31, "╆")]            // Regent St (top-right inner ┼)
    [InlineData(9, "╆━━━━━━━━━━┱")]  // Pentonville Rd (bottom-left inner ┼)
    [InlineData(11, "╃")]            // Pall Mall (bottom-left inner ┼)
    [InlineData(1, "┲━━━━━━━━━━╅")]  // Old Kent Rd (bottom-right inner ┼)
    [InlineData(39, "╄")]            // Mayfair (bottom-right inner ┼)
    public void CurrentPlayerBorder_InnerFourWayJunctions_UseExactMixedGlyph(int position, string expectedSnippet)
    {
        var tiles = CreateSampleGameView().Tiles;
        var aliceId = new AccountId(Guid.NewGuid());
        var players = new List<AccountSnapshot>
        {
            new(aliceId, "Alice", "🎩", 1500, position, false, 0, 0, false, [], Type: AccountType.Player),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var view = new GameView(1, aliceId, tiles, players, props, 32, 12);

        var board = new BoardView();
        board.UpdateState(view, eventLine: null, dice: null);
        var screen = RenderHeadless(board, cols: 130, rows: 60);

        Assert.Contains(expectedSnippet, screen);
    }

    [Fact]
    public void ScrollEvents_StaysPinnedWhenNewEventsArrive()
    {
        var board = new BoardView();
        var view = CreateSampleGameView();
        for (var i = 1; i <= 25; i++)
            board.UpdateState(view, $"Event {i}", null);

        RenderHeadless(board, cols: 130, rows: 60);
        board.ScrollEvents(+2);
        var before = RenderHeadless(board, cols: 130, rows: 60);
        Assert.Contains("Recent events (scrolled):", before);

        board.UpdateState(view, "Event 26", null);
        var after = RenderHeadless(board, cols: 130, rows: 60);
        Assert.Contains("Recent events (scrolled):", after);
        Assert.DoesNotContain("Event 26", after);
    }

    [Fact]
    public void GoTile_WrapsVisitorsAroundFlagAndHidesFlagAtFive()
    {
        var tiles = UkEditionLoader.LoadBoard().Tiles;
        var props = tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
        var ids = Enumerable.Range(0, 5).Select(_ => new AccountId(Guid.NewGuid())).ToList();
        string[] names = ["Brad", "Oliver", "Isaac", "Maria", "Hannah"];

        // 3 players on GO: ❷ ❸ to the left of 🏁, ❹ to the right of 🏁
        var players3 = Enumerable.Range(0, 4)
            .Select(i => new AccountSnapshot(ids[i], names[i], "🎩", 1500, i == 0 ? 5 : 0, false, 0, 0, false, [], Type: AccountType.Player))
            .ToList();
        var bv3 = new BoardView();
        bv3.UpdateState(new GameView(12, ids[0], tiles, players3, props, 32, 12), null, null);
        var screen3 = RenderHeadless(bv3, cols: 130, rows: 40);
        var goLine3 = screen3.Split('\n').First(l => l.Contains("🏁"));
        var idx2 = goLine3.IndexOf('❷');
        var idxFlag = goLine3.IndexOf("🏁", StringComparison.Ordinal);
        var idx4 = goLine3.IndexOf('❹');
        Assert.True(idx2 >= 0 && idxFlag > idx2 && idx4 > idxFlag,
            $"Expected ❷ before 🏁 and ❹ after 🏁, got: {goLine3}");

        // 4 players on GO: ❶ ❷ to the left of 🏁, ❸ ❹ to the right of 🏁
        var players4 = Enumerable.Range(0, 4)
            .Select(i => new AccountSnapshot(ids[i], names[i], "🎩", 1500, 0, false, 0, 0, false, [], Type: AccountType.Player))
            .ToList();
        var bv4 = new BoardView();
        bv4.UpdateState(new GameView(12, ids[0], tiles, players4, props, 32, 12), null, null);
        var screen4 = RenderHeadless(bv4, cols: 130, rows: 40);
        var goLine4 = screen4.Split('\n').First(l => l.Contains("🏁"));
        var i1 = goLine4.IndexOf('❶');
        var i2 = goLine4.IndexOf('❷');
        var iFlag4 = goLine4.IndexOf("🏁", StringComparison.Ordinal);
        var i3 = goLine4.IndexOf('❸');
        var i4 = goLine4.IndexOf('❹');
        Assert.True(i1 >= 0 && i2 > i1 && iFlag4 > i2 && i3 > iFlag4 && i4 > i3,
            $"Expected ❶ ❷ before 🏁 and ❸ ❹ after 🏁, got: {goLine4}");

        // 5 players on GO: icon hidden, all 5 pills rendered
        var players5 = Enumerable.Range(0, 5)
            .Select(i => new AccountSnapshot(ids[i], names[i], "🎩", 1500, 0, false, 0, 0, false, [], Type: AccountType.Player))
            .ToList();
        var bv5 = new BoardView();
        bv5.UpdateState(new GameView(12, ids[0], tiles, players5, props, 32, 12), null, null);
        var screen5 = RenderHeadless(bv5, cols: 130, rows: 40);
        var goLine5 = screen5.Split('\n').First(l => l.Contains('❶') && l.Contains('❺'));
        Assert.DoesNotContain("🏁", goLine5);
        Assert.Contains("❶", goLine5);
        Assert.Contains("❺", goLine5);
    }

    [Fact]
    public void UpdateState_TurnStartedClearsStaleDice()
    {
        var view = CreateSampleGameView();
        var bv = new BoardView();
        bv.UpdateState(view, "Alice rolled 4+3", (4, 3, false, "Alice"));
        var before = RenderHeadless(bv, cols: 130, rows: 45);
        Assert.Contains("Alice rolled 7", before);

        bv.UpdateState(view, "Turn 2: Bob", null);
        var after = RenderHeadless(bv, cols: 130, rows: 45);
        Assert.DoesNotContain("Alice rolled 7", after);
    }

    [Fact]
    public void SetPendingActivity_RendersLiveCountdownAndClearsOnNextEvent()
    {
        var view = CreateSampleGameView();
        var bv = new BoardView();
        bv.UpdateState(view, "Turn 1: Alice", null);
        bv.SetPendingActivity("Waiting for Alice — deciding to buy", DateTimeOffset.UtcNow.AddSeconds(42));

        var waiting = RenderHeadless(bv, cols: 130, rows: 45);
        Assert.Contains("Waiting for Alice — deciding to buy (", waiting);
        Assert.Contains("s)", waiting);

        // Mutating in place replaces the previous line
        bv.SetPendingActivity("Waiting for Alice — choosing partner", DateTimeOffset.UtcNow.AddSeconds(58));
        var mutated = RenderHeadless(bv, cols: 130, rows: 45);
        Assert.DoesNotContain("deciding to buy", mutated);
        Assert.Contains("choosing partner", mutated);

        // Next real event clears the live line
        bv.UpdateState(view, "Alice bought Old Kent Road", null);
        var cleared = RenderHeadless(bv, cols: 130, rows: 45);
        Assert.DoesNotContain("choosing partner", cleared);
        Assert.Contains("Alice bought Old Kent Road", cleared);
    }
}
