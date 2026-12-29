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
            Height = Dim.Fill(1),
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
            Text = " Turn 0  |  Free Parking: £0  |  Q: Quit",
        };
        _statusBar.Add(_statusLabel);

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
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
    }

    public void ShowTurnBar(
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

        // Powerline-style lead badge
        var badgeBg = new Color(0, 120, 180);
        AddSeg(" Your Turn ", Color.White, badgeBg);
        AddSeg("", badgeBg, bg);
        AddSeg(" ", Color.Gray, bg);

        var hasBuild = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.BuildHouse);
        var hasSell = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.SellHouse);
        var hasMortgage = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.MortgageProperty);
        var hasUnmortgage = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.UnmortgageProperty);
        var hasTrade = actions.Any(a => a is Monopoly.Core.Abstractions.GameAction.ProposeTrade);
        var endAction = actions.OfType<Monopoly.Core.Abstractions.GameAction.EndTurnManagement>().FirstOrDefault();

        void AddKey(string key, string label)
        {
            AddSeg($"[{key}]", Color.BrightCyan, bg);
            AddSeg($" {label}  ", Color.White, bg);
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
                onSelected(actions.First(a => a is Monopoly.Core.Abstractions.GameAction.ProposeTrade));
            }
        };

        _statusBar.SetNeedsLayout();
        _statusBar.SetNeedsDraw();
    }

    public void ClearTurnBar()
    {
        _turnKeyHandler = null;
        _statusBar.RemoveAll();
        _statusBar.Add(_statusLabel);
        _statusBar.SetNeedsLayout();
        _statusBar.SetNeedsDraw();
    }

    public void UpdateState(GameView view, string? eventLine, (int D1, int D2, bool IsDouble, string Roller)? dice)
    {
        _statusLabel.Text = $" Turn {view.TurnNumber}  |  Free Parking: £{view.FreeParkingPot}  |  Q: Quit";
        _boardView.UpdateState(view, eventLine, dice);
    }
}
