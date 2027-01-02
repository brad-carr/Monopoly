using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    public static Dialog CreateMortgageDialog(
        GameView view,
        IReadOnlyList<GameAction.MortgageProperty> mortgageActions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyList<GameAction>>? onBatchSelected = null)
    {
        var me = (BoardView.LocalPlayerId.HasValue
                ? view.Players.FirstOrDefault(p => p.Id == BoardView.LocalPlayerId.Value)
                : null)
            ?? view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var cash = me?.Cash ?? 0;
        var positions = mortgageActions.Select(a => a.Position).Distinct().OrderBy(p => p).ToList();
        var maxNameW = positions.Count > 0 ? positions.Max(p => view.Tiles[p].Name.Length) : 10;
        var selected = new HashSet<int>();

        int TotalRaised() => selected.Sum(p => view.Tiles[p].MortgageValue);

        var dialog = new Dialog
        {
            Title = " Mortgage Properties ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 58,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 6),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var normalAttr = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal);
        var bg = normalAttr.Background;

        var rowLabels = new Dictionary<int, Label>();
        var rowChecks = new Dictionary<int, Label>();
        var rowY = 1;

        string FormatRow(int pos)
        {
            var tile = view.Tiles[pos];
            return $" Mortgage {tile.Name.PadRight(maxNameW)} (+{BoardView.ActiveCurrencySymbol}{tile.MortgageValue,3})";
        }

        var footerLbl = new Label
        {
            X = 1,
            Y = rowY + positions.Count + 1,
            Width = Dim.Fill(1),
            Height = 1,
        };

        var hintLbl = new Label
        {
            X = 1,
            Y = rowY + positions.Count + 2,
            Width = Dim.Fill(1),
            Height = 1,
            Text = "Space toggle   Enter confirm",
        };
        hintLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));

        void Refresh()
        {
            foreach (var p in positions)
            {
                if (rowLabels.TryGetValue(p, out var l))
                {
                    l.Text = FormatRow(p);
                    l.SetNeedsDraw();
                }
                if (rowChecks.TryGetValue(p, out var c))
                {
                    c.Text = selected.Contains(p) ? "[x]" : "[ ]";
                    c.SetNeedsDraw();
                }
            }
            var raised = TotalRaised();
            footerLbl.Text = $"Selected: +{BoardView.ActiveCurrencySymbol}{raised} (new balance: {BoardView.ActiveCurrencySymbol}{cash + raised})";
            footerLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(raised > 0 ? Terminal.Gui.Drawing.Color.BrightGreen : Terminal.Gui.Drawing.Color.Gray, bg)));
            footerLbl.SetNeedsDraw();
        }

        foreach (var pos in positions)
        {
            var captured = pos;
            var checkFg = BoardView.GetGroupAccentColor(view.Tiles[pos].ColorGroup, bg);
            var checkLbl = new Label
            {
                X = 1,
                Y = rowY,
                Width = 3,
                Height = 1,
                CanFocus = false,
                Text = "[ ]",
            };
            checkLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(checkFg, bg)));
            rowChecks[pos] = checkLbl;
            dialog.Add(checkLbl);

            var initialText = FormatRow(pos);
            var lbl = new Label
            {
                X = 4,
                Y = rowY++,
                Width = initialText.Length,
                Height = 1,
                CanFocus = true,
                Text = initialText,
            };
            lbl.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                {
                    if (!selected.Add(captured))
                        selected.Remove(captured);
                    Refresh();
                    e.Handled = true;
                }
            };
            rowLabels[pos] = lbl;
            dialog.Add(lbl);
        }

        dialog.Add(footerLbl, hintLbl);
        Refresh();

        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(cancelBtn);


        var confirmBtn = new Button { Text = "Confirm", IsDefault = true };
        confirmBtn.Accepting += (_, e) =>
        {
            if (selected.Count > 0)
            {
                var batch = positions.Where(selected.Contains).Select(p => (GameAction)new GameAction.MortgageProperty(p)).ToList();
                dialog.RequestStop();
                if (onBatchSelected is not null)
                    onBatchSelected(batch);
                else
                    onSelected(batch[0]);
            }
            else
            {
                dialog.RequestStop();
            }
            e.Handled = true;
        };
        dialog.AddButton(confirmBtn);

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                dialog.RequestStop();
                e.Handled = true;
            }
        };

        if (positions.Count > 0 && rowLabels.TryGetValue(positions[0], out var first))
            first.SetFocus();

        return dialog;
    }

}
