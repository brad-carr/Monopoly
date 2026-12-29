using Monopoly.Core.Model;
using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public sealed class MonopolyTuiApp : Window
{
    private readonly BoardView _boardView;
    private readonly Label _statusLabel;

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

        _statusLabel = new Label
        {
            X = 0,
            Y = Pos.AnchorEnd(1),
            Width = Dim.Fill(),
            Height = 1,
            Text = " Turn 0  |  Free Parking: £0  |  Q: Quit",
        };

        Add(_boardView, _statusLabel);
    }

    public void UpdateState(GameView view, string? eventLine, (int D1, int D2, bool IsDouble, string Roller)? dice)
    {
        _statusLabel.Text = $" Turn {view.TurnNumber}  |  Free Parking: £{view.FreeParkingPot}  |  Q: Quit";
        _boardView.UpdateState(view, eventLine, dice);
    }
}
