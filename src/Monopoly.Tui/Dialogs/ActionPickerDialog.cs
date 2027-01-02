using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    public static Dialog CreateActionPickerDialog(
        string title,
        GameView view,
        IReadOnlyList<GameAction> choices,
        Action<GameAction> onChosen,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        int PosOf(GameAction a) => a switch
        {
            GameAction.BuildHouse b => b.Position,
            GameAction.SellHouse s => s.Position,
            GameAction.MortgageProperty m => m.Position,
            GameAction.UnmortgageProperty u => u.Position,
            _ => int.MaxValue,
        };

        var ordered = choices.OrderBy(PosOf).ToList();
        var maxNameW = ordered.Max(a => PosOf(a) < view.Tiles.Count ? view.Tiles[PosOf(a)].Name.Length : 10);

        string FormatRow(GameAction a) => a switch
        {
            GameAction.BuildHouse b => $" {view.Tiles[b.Position].Name.PadRight(maxNameW)}  (-{BoardView.ActiveCurrencySymbol}{view.Tiles[b.Position].HouseCost})",
            GameAction.SellHouse s => $" ⌂ {view.Tiles[s.Position].Name.PadRight(maxNameW)}  (+{BoardView.ActiveCurrencySymbol}{view.Tiles[s.Position].HouseCost / 2})",
            GameAction.MortgageProperty m => $" {view.Tiles[m.Position].Name.PadRight(maxNameW)}  (+{BoardView.ActiveCurrencySymbol}{view.Tiles[m.Position].MortgageValue})",
            GameAction.UnmortgageProperty u => $" {view.Tiles[u.Position].Name.PadRight(maxNameW)}  (-{BoardView.ActiveCurrencySymbol}{(int)Math.Ceiling(view.Tiles[u.Position].MortgageValue * 1.1)})",
            _ => $" {a}",
        };

        var dialog = new Dialog
        {
            Title = $" {title} ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 52,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 4),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var items = new System.Collections.ObjectModel.ObservableCollection<string>(ordered.Select(FormatRow));
        var list = new ListView
        {
            X = 1,
            Y = 1,
            Width = Dim.Fill(1),
            Height = Math.Max(1, ordered.Count),
            Source = new ListWrapper<string>(items),
            CanFocus = true,
            SelectedItem = 0,
        };
        dialog.Add(list);

        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i] is GameAction.SellHouse sh)
            {
                var rowIdx = i;
                var update = AddHouseIconWithShims(
                    dialog,
                    iconX: 2,
                    y: 1 + i,
                    group: view.Tiles[sh.Position].ColorGroup,
                    isFocused: () => list.SelectedItem == rowIdx,
                    getNormalBg: () => dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background,
                    getFocusBg: () => list.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Highlight).Background);
                list.ValueChanged += (_, _) => update();
            }
        }

        void Confirm()
        {
            if (list.SelectedItem is { } idx && idx >= 0 && idx < ordered.Count)
            {
                var chosen = ordered[idx];
                dialog.RequestStop();
                onChosen(chosen);
            }
        }

        list.Accepting += (_, e) =>
        {
            Confirm();
            e.Handled = true;
        };

        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(cancelBtn);


        var selectBtn = new Button { Text = "Select", IsDefault = true };
        selectBtn.Accepting += (_, e) =>
        {
            Confirm();
            e.Handled = true;
        };
        dialog.AddButton(selectBtn);

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                dialog.RequestStop();
                e.Handled = true;
            }
        };

        list.SetFocus();
        return dialog;
    }

}
