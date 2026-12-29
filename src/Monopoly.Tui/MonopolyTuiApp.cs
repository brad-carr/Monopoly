using Monopoly.Core.Model;
using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public sealed class MonopolyTuiApp : Window
{
    private readonly BoardView _boardView;
    private readonly View _statusBar;
    private readonly Label _statusLabel;
    private Action<Terminal.Gui.Input.Key>? _turnKeyHandler;
    private object? _walkerTimeout;

    private void StopWalker()
    {
        if (_walkerTimeout is not null)
        {
            App?.RemoveTimeout(_walkerTimeout);
            _walkerTimeout = null;
        }
    }

    public int StatsTableBottomY => _boardView.StatsTableBottomY;

    public void SetDimmed(bool dimmed, IReadOnlyDictionary<int, Terminal.Gui.Drawing.Color>? highlightedPositions = null)
    {
        _boardView.HighlightedPositions = highlightedPositions;
        _boardView.IsDimmed = dimmed;
    }

    public MonopolyTuiApp()
    {
        Title = string.Empty;
        BorderStyle = LineStyle.None;

        _boardView = new BoardView
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Fill(3),
        };

        _statusBar = new View
        {
            X = 0,
            Y = Pos.AnchorEnd(1),
            Width = Dim.Fill(),
            Height = 1,
        };

        _statusLabel = new Label
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = 1,
            Text = string.Empty,
        };
        _statusBar.Add(_statusLabel);

        KeyDown += (_, e) =>
        {
            if (e.KeyCode is Terminal.Gui.Drivers.KeyCode.Esc or Terminal.Gui.Drivers.KeyCode.Q)
            {
                ConfirmQuit();
                e.Handled = true;
                return;
            }
            if (_turnKeyHandler is { } handler)
            {
                handler(e);
                e.Handled = true;
            }
        };

        Add(_boardView, _statusBar);
        AddQuitHint();
    }

    private void AddQuitHint(Color? bgOverride = null)
    {
        var baseAttr = GetAttributeForRole(VisualRole.Normal);
        var bg = bgOverride ?? baseAttr.Background;
        var qLbl = new Label
        {
            X = 114,
            Y = 0,
            Width = 3,
            Height = 1,
            Text = "[Q]",
        };
        qLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.BrightCyan, bg)));
        var quitLbl = new Label
        {
            X = 117,
            Y = 0,
            Width = 5,
            Height = 1,
            Text = " Quit",
        };
        quitLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, bg)));
        _statusBar.Add(qLbl, quitLbl);
    }

    private void ConfirmQuit()
    {
        var dialog = new Dialog
        {
            Title = " Quit Game? ",
            X = 27,
            Y = StatsTableBottomY > 0 ? StatsTableBottomY + 1 : Pos.Center(),
            Width = 44,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 6),
        };
        dialog.SetScheme(GetScheme());

        var lbl = new Label
        {
            X = 1,
            Y = 1,
            Width = Dim.Fill(1),
            Height = 1,
            Text = "Are you sure you want to quit?",
        };
        dialog.Add(lbl);

        var shouldQuit = false;
        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            dialog.RequestStop();
            e.Handled = true;
        };

        var quitBtn = new Button { Text = "Quit", IsDefault = true };
        quitBtn.Accepting += (_, e) =>
        {
            shouldQuit = true;
            dialog.RequestStop();
            e.Handled = true;
        };

        dialog.AddButton(cancelBtn);
        dialog.AddButton(quitBtn);

        SetDimmed(true);
        try
        {
            App?.Run(dialog);
        }
        finally
        {
            dialog.Dispose();
            SetDimmed(false);
        }

        if (shouldQuit)
            App?.RequestStop(this);
    }

    public void ShowTurnBar(
        GameView view,
        IReadOnlyList<Monopoly.Core.Abstractions.GameAction> actions,
        Action<Monopoly.Core.Abstractions.GameAction> onSelected)
    {
        _statusBar.RemoveAll();
        var x = 0;
        var baseAttr = GetAttributeForRole(VisualRole.Normal);
        var bg = baseAttr.Background;

        void AddSeg(string text, Color fg, Color segBg)
        {
            var lbl = new Label
            {
                X = x,
                Y = 0,
                Width = text.Length,
                Height = 1,
                Text = text,
            };
            lbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(fg, segBg)));
            _statusBar.Add(lbl);
            x += text.Length;
        }

        // Powerline-style subtle slate bar matching the inactive breadcrumb pill (#313244)
        var barBg = new Color(49, 50, 68);
        var barFill = new Label
        {
            X = 0,
            Y = 0,
            Width = 122,
            Height = 1,
            Text = new string(' ', 122),
        };
        barFill.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, barBg)));
        _statusBar.Add(barFill);

        var badgeBg = new Color(0, 120, 180);
        AddSeg(" Your Turn ", Color.White, badgeBg);
        AddSeg("", badgeBg, barBg);
        AddSeg(" ", Color.Gray, barBg);

        var hasBuild = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.BuildHouse);
        var hasSell = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.SellHouse);
        var hasMortgage = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.MortgageProperty);
        var hasUnmortgage = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.UnmortgageProperty);
        var opponents = view.Players
            .Where(p => p.Type == AccountType.Player && !p.IsBankrupt && p.Id != view.CurrentPlayerId)
            .ToList();
        var hasTrade = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.ProposeTrade) || opponents.Count > 0;
        var endAction = actions.OfType<Monopoly.Core.Abstractions.GameAction.EndTurnManagement>().FirstOrDefault();

        void AddKey(string key, string label)
        {
            AddSeg($"[{key}]", Color.BrightCyan, barBg);
            AddSeg($" {label}  ", Color.White, barBg);
        }

        if (hasBuild) AddKey("B", "Build");
        if (hasSell) AddKey("S", "Sell");
        if (hasMortgage) AddKey("M", "Mortgage");
        if (hasUnmortgage) AddKey("U", "Unmortgage");
        if (hasTrade) AddKey("T", "Trade");
        AddKey("Enter", "End Turn");

        _turnKeyHandler = key =>
        {
            var k = key.KeyCode;
            if (k == Terminal.Gui.Drivers.KeyCode.Enter && endAction is not null)
            {
                ClearTurnBar();
                onSelected(endAction);
            }
            else if (k == Terminal.Gui.Drivers.KeyCode.B && hasBuild)
            {
                ClearTurnBar();
                onSelected(actions.First(a => a is Monopoly.Core.Abstractions.GameAction.BuildHouse));
            }
            else if (k == Terminal.Gui.Drivers.KeyCode.S && hasSell)
            {
                ClearTurnBar();
                onSelected(actions.First(a => a is Monopoly.Core.Abstractions.GameAction.SellHouse));
            }
            else if (k == Terminal.Gui.Drivers.KeyCode.M && hasMortgage)
            {
                ClearTurnBar();
                onSelected(actions.First(a => a is Monopoly.Core.Abstractions.GameAction.MortgageProperty));
            }
            else if (k == Terminal.Gui.Drivers.KeyCode.U && hasUnmortgage)
            {
                ClearTurnBar();
                onSelected(actions.First(a => a is Monopoly.Core.Abstractions.GameAction.UnmortgageProperty));
            }
            else if (k == Terminal.Gui.Drivers.KeyCode.T && hasTrade)
            {
                ClearTurnBar();
                var tradeSeed = actions.OfType<Monopoly.Core.Abstractions.GameAction.ProposeTrade>().FirstOrDefault()
                    ?? new Monopoly.Core.Abstractions.GameAction.ProposeTrade(opponents[0].Id, 0, 0, [], []);
                onSelected(tradeSeed);
            }
        };

        _statusBar.Y = _boardView.BoardBottomY > 0 ? _boardView.BoardBottomY + 2 : Pos.AnchorEnd(1);
        _statusBar.SetNeedsLayout();
        _statusBar.SetNeedsDraw();
        AddQuitHint(barBg);

        StopWalker();
        var walkerStart = x + 1;
        var walkerEnd = 111; // 1 cell clearance before [Q] Quit at column 114
        if (walkerStart < walkerEnd)
        {
            var walkerX = walkerEnd;
            var frame = 0;
            var walkerLbl = new Label
            {
                X = walkerX,
                Y = 0,
                Width = 2,
                Height = 1,
                Text = "🚶",
            };
            walkerLbl.SetScheme(new Scheme(new Terminal.Gui.Drawing.Attribute(Color.White, barBg)));
            _statusBar.Add(walkerLbl);

            _walkerTimeout = App?.AddTimeout(TimeSpan.FromMilliseconds(160), () =>
            {
                walkerX--;
                if (walkerX < walkerStart)
                    walkerX = walkerEnd;
                frame = 1 - frame;
                walkerLbl.Text = frame == 0 ? "🚶" : "🏃";
                walkerLbl.X = walkerX;
                _statusBar.SetNeedsDraw();
                return true;
            });
        }
    }

    public void ClearTurnBar()
    {
        StopWalker();
        _turnKeyHandler = null;
        _statusBar.RemoveAll();
        _statusBar.Add(_statusLabel);
        AddQuitHint();
        _statusBar.SetNeedsLayout();
        _statusBar.SetNeedsDraw();
    }

    public void UpdateState(GameView view, string? eventLine, (int D1, int D2, bool IsDouble, string Roller)? dice)
    {
        _boardView.UpdateState(view, eventLine, dice);
    }
}
