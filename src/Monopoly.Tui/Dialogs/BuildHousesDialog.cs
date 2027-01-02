using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    public static Dialog CreateBuildHousesDialog(
        GameView view,
        IReadOnlyList<GameAction.BuildHouse> buildActions,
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
        var eligibleGroups = buildActions.Select(a => view.Tiles[a.Position].ColorGroup).ToHashSet();
        var positions = view.Tiles
            .Where(t => eligibleGroups.Contains(t.ColorGroup) &&
                        (me?.OwnedPositions.Contains(t.Position) ?? false) &&
                        !(view.Properties.FirstOrDefault(p => p.Position == t.Position)?.IsMortgaged ?? false))
            .Select(t => t.Position)
            .OrderBy(p => p)
            .ToList();
        var maxNameW = positions.Count > 0 ? positions.Max(p => view.Tiles[p].Name.Length) : 10;

        var currentHouses = positions.ToDictionary(
            p => p,
            p => view.Properties.FirstOrDefault(pr => pr.Position == p)?.Houses ?? 0);
        var added = positions.ToDictionary(p => p, _ => 0);

        int TotalCost() => positions.Sum(p => added[p] * view.Tiles[p].HouseCost);

        var dialog = new Dialog
        {
            Title = " Build Houses ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 62,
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
            var cur = currentHouses[pos];
            var add = added[pos];
            var badge = cur + add == 5 ? " [H] " : $"[{cur + add}/5]";
            return $" Build ⌂ {tile.Name.PadRight(maxNameW)} {badge} (-{BoardView.ActiveCurrencySymbol}{tile.HouseCost,3} ea)";
        }

        var footerLbl = new Label
        {
            X = 1,
            Y = rowY + positions.Count + 1,
            Width = Dim.Fill(1),
            Height = 1,
        };

        var bankY = rowY + positions.Count + 2;
        var bankPrefixLbl = new Label { X = 1, Y = bankY, Width = 16, Height = 1, Text = "Bank remaining: " };
        bankPrefixLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));
        var bankHousesLbl = new Label { X = 17, Y = bankY, Width = 12, Height = 1 };
        var bankSepLbl = new Label { X = 29, Y = bankY, Width = 2, Height = 1, Text = ", " };
        bankSepLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));
        var bankHotelsLbl = new Label { X = 31, Y = bankY, Width = 14, Height = 1 };

        var hintY = rowY + positions.Count + 3;
        var hintKeyScheme = new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.BrightYellow, bg));
        var hintTextScheme = new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg));
        Label MakeHint(string text, int x, Terminal.Gui.Drawing.Scheme sc)
        {
            var l = new Label { X = x, Y = hintY, Width = text.Length, Height = 1, Text = text };
            l.SetScheme(sc);
            return l;
        }
        var hintKey1 = MakeHint("←/→", 1, hintKeyScheme);
        var hintTxt1 = MakeHint(" adjust houses   ", 4, hintTextScheme);
        var hintKey2 = MakeHint("Space", 21, hintKeyScheme);
        var hintTxt2 = MakeHint(" toggle", 26, hintTextScheme);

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
                    c.Text = added[p] > 0 ? "[x]" : "[ ]";
                    c.SetNeedsDraw();
                }
            }
            var cost = TotalCost();
            var sign = cost > 0 ? "-" : "";
            footerLbl.Text = $"Selected: {sign}{BoardView.ActiveCurrencySymbol}{cost} (new balance: {BoardView.ActiveCurrencySymbol}{cash - cost})";
            footerLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(cost > 0 ? Terminal.Gui.Drawing.Color.BrightCyan : Terminal.Gui.Drawing.Color.Gray, bg)));
            footerLbl.SetNeedsDraw();

            var housesDelta = 0;
            var hotelsDelta = 0;
            foreach (var p in positions)
            {
                var cur = currentHouses[p];
                var post = cur + added[p];
                if (post == 5 && cur < 5)
                {
                    hotelsDelta++;
                    housesDelta -= cur;
                }
                else if (post < 5)
                {
                    housesDelta += post - cur;
                }
            }
            var housesLeft = view.AvailableHouses - housesDelta;
            var hotelsLeft = view.AvailableHotels - hotelsDelta;
            var housesText = $"⌂{housesLeft} houses";
            var hotelsText = $"⌂{hotelsLeft} hotels";
            bankHousesLbl.Text = housesText;
            bankHousesLbl.Width = housesText.Length;
            bankHousesLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(
                    housesLeft == 0 ? Terminal.Gui.Drawing.Color.BrightYellow : Terminal.Gui.Drawing.Color.Gray,
                    bg)));
            bankSepLbl.X = 17 + housesText.Length;
            bankHotelsLbl.X = 17 + housesText.Length + 2;
            bankHotelsLbl.Text = hotelsText;
            bankHotelsLbl.Width = hotelsText.Length;
            bankHotelsLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(
                    hotelsLeft == 0 ? Terminal.Gui.Drawing.Color.BrightYellow : Terminal.Gui.Drawing.Color.Gray,
                    bg)));
            bankHousesLbl.SetNeedsDraw();
            bankSepLbl.SetNeedsDraw();
            bankHotelsLbl.SetNeedsDraw();
        }

        bool CanAffordBankInventory(int pick, int step)
        {
            var housesDelta = 0;
            var hotelsDelta = 0;
            foreach (var p in positions)
            {
                var cur = currentHouses[p];
                var post = cur + added[p] + (p == pick ? step : 0);
                if (post == 5 && cur < 5)
                {
                    hotelsDelta++;
                    housesDelta -= cur; // 4 houses returned to bank
                }
                else if (post < 5)
                {
                    housesDelta += post - cur;
                }
            }
            return housesDelta <= view.AvailableHouses && hotelsDelta <= view.AvailableHotels;
        }

        void Adjust(int pos, int delta)
        {
            var group = view.Tiles[pos].ColorGroup;
            var siblings = positions.Where(p => view.Tiles[p].ColorGroup == group).ToList();
            int PostLevel(int p) => currentHouses[p] + added[p];

            if (delta > 0)
            {
                var targetLevel = PostLevel(pos);
                // Find first sibling lagging behind current row's post-build level
                var lagging = siblings.FirstOrDefault(s => PostLevel(s) < targetLevel && PostLevel(s) < 5);
                var pick = siblings.Any(s => PostLevel(s) < targetLevel && PostLevel(s) < 5) ? lagging : pos;
                if (PostLevel(pick) < 5 &&
                    TotalCost() + view.Tiles[pick].HouseCost <= cash &&
                    CanAffordBankInventory(pick, 1))
                {
                    added[pick]++;
                }
            }
            else if (delta < 0)
            {
                var targetLevel = PostLevel(pos);
                // Find last sibling ahead of current row's post-build level
                var ahead = siblings.LastOrDefault(s => PostLevel(s) > targetLevel && added[s] > 0);
                var pick = siblings.Any(s => PostLevel(s) > targetLevel && added[s] > 0) ? ahead : pos;
                if (added[pick] > 0 && CanAffordBankInventory(pick, -1))
                    added[pick]--;
            }

            Refresh();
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
                if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight)
                {
                    Adjust(captured, +1);
                    e.Handled = true;
                }
                else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
                {
                    Adjust(captured, -1);
                    e.Handled = true;
                }
                else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                {
                    Adjust(captured, added[captured] > 0 ? -1 : +1);
                    e.Handled = true;
                }
            };
            rowLabels[pos] = lbl;
            dialog.Add(lbl);

            var updateShims = AddHouseIconWithShims(
                dialog,
                iconX: 12,
                y: lbl.Y,
                group: view.Tiles[pos].ColorGroup,
                isFocused: () => lbl.HasFocus,
                getNormalBg: () => bg,
                getFocusBg: () => dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Focus).Background);
            lbl.HasFocusChanged += (_, _) => updateShims();
        }

        dialog.Add(footerLbl, bankPrefixLbl, bankHousesLbl, bankSepLbl, bankHotelsLbl, hintKey1, hintTxt1, hintKey2, hintTxt2);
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
            var maxAdd = positions.Count > 0 ? positions.Max(p => added[p]) : 0;
            if (maxAdd > 0)
            {
                var batch = new List<GameAction>();
                for (var r = 0; r < maxAdd; r++)
                {
                    foreach (var p in positions)
                    {
                        if (added[p] > r)
                            batch.Add(new GameAction.BuildHouse(p));
                    }
                }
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
