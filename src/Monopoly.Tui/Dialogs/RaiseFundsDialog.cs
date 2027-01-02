using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    public static (Dialog Dialog, ListView List) CreateRaiseFundsDialog(
        GameView view,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyDictionary<int, Terminal.Gui.Drawing.Color>>? onHighlightChanged = null,
        Action<IReadOnlyList<GameAction>>? onBatchSelected = null)
    {
        var me = (BoardView.LocalPlayerId.HasValue
                ? view.Players.FirstOrDefault(p => p.Id == BoardView.LocalPlayerId.Value)
                : null)
            ?? view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var currentCash = me?.Cash ?? 0;
        var bankruptAction = actions.OfType<GameAction.DeclareBankruptcy>().FirstOrDefault();
        var shortfall = bankruptAction?.Shortfall ?? 0;

        var raiseActions = actions
            .Where(a => a is GameAction.SellHouse or GameAction.MortgageProperty)
            .ToList();

        int ActionPos(GameAction a) => a switch
        {
            GameAction.SellHouse s => s.Position,
            GameAction.MortgageProperty m => m.Position,
            _ => -1,
        };

        int ActionProceeds(GameAction a) => a switch
        {
            GameAction.SellHouse s => view.GetHouseSellProceeds(s.Position),
            GameAction.MortgageProperty m => view.Tiles[m.Position].MortgageValue,
            _ => 0,
        };

        string ActionName(GameAction a) => a switch
        {
            GameAction.SellHouse s => $"Sell ⌂ {view.Tiles[s.Position].Name}",
            GameAction.MortgageProperty m => $"Mortgage {view.Tiles[m.Position].Name}",
            _ => a.GetType().Name,
        };

        var maxNameW = raiseActions.Count > 0 ? raiseActions.Max(a => ActionName(a).Length) : 0;
        var maxAmtW = raiseActions.Count > 0 ? raiseActions.Max(a => ActionProceeds(a).ToString().Length) : 0;

        var selectedCounts = new int[raiseActions.Count];
        var houseCounts = raiseActions.Select(a => a is GameAction.SellHouse s
            ? Math.Max(1, view.Properties.FirstOrDefault(p => p.Position == s.Position)?.Houses ?? 1)
            : 0).ToArray();
        // For SellHouse rows, allow stepping 0..houses AND one extra step (houses + 1) to sell all + mortgage
        var maxCounts = raiseActions.Select((a, idx) => a is GameAction.SellHouse
            ? houseCounts[idx] + 1
            : 1).ToArray();

        int StepProceeds(int idx, int step)
        {
            var a = raiseActions[idx];
            if (a is GameAction.SellHouse s)
            {
                var h = houseCounts[idx];
                var unit = view.GetHouseSellProceeds(s.Position);
                return step <= h
                    ? step * unit
                    : (h * unit) + view.Tiles[s.Position].MortgageValue;
            }
            return step > 0 ? ActionProceeds(a) : 0;
        }

        var dialog = new Dialog
        {
            Title = shortfall > 0 ? $" Raise Funds — Shortfall {BoardView.ActiveCurrencySymbol}{shortfall} " : " Raise Funds ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 68,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 6),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var normalAttr = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal);
        var bg = normalAttr.Background;
        var recentBids = new List<string>();

        var content = new View
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Auto(DimAutoStyle.Content),
            CanFocus = true,
        };
        dialog.Add(content);

        var rowY = 1;
        var footerLbl = new Label
        {
            X = 1,
            Width = Dim.Fill(1),
            Height = 1,
        };
        var hintContainer = new View
        {
            X = 1,
            Width = Dim.Fill(1),
            Height = 1,
        };

        void UpdateKeyHint(int focusedIdx)
        {
            hintContainer.RemoveAll();
            var hx = 0;
            void AddHint(string text, Terminal.Gui.Drawing.Color fg)
            {
                var h = new Label
                {
                    X = hx,
                    Y = 0,
                    Width = text.Length,
                    Height = 1,
                    Text = text,
                };
                h.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(fg, bg)));
                hintContainer.Add(h);
                hx += text.Length;
            }

            if (focusedIdx >= 0 && focusedIdx < raiseActions.Count && raiseActions[focusedIdx] is GameAction.SellHouse)
            {
                AddHint("←/→", Terminal.Gui.Drawing.Color.BrightCyan);
                AddHint(" adjust houses / mortgage   ", Terminal.Gui.Drawing.Color.Gray);
                AddHint("Space", MonopolyTheme.Gold);
                AddHint(" toggle", Terminal.Gui.Drawing.Color.Gray);
            }
            else
            {
                AddHint("Space", MonopolyTheme.Gold);
                AddHint(" toggle mortgage", Terminal.Gui.Drawing.Color.Gray);
            }
            hintContainer.SetNeedsLayout();
            hintContainer.SetNeedsDraw();
        }

        var rowChecks = new Label[raiseActions.Count];
        void RefreshFooterAndHighlights()
        {
            for (var i = 0; i < rowChecks.Length; i++)
            {
                if (rowChecks[i] is not null)
                {
                    rowChecks[i].Text = selectedCounts[i] > 0 ? "[x]" : "[ ]";
                    rowChecks[i].SetNeedsDraw();
                }
            }
            var proceeds = 0;
            for (var i = 0; i < raiseActions.Count; i++)
                proceeds += StepProceeds(i, selectedCounts[i]);

            var newBalance = currentCash + proceeds;
            var remaining = Math.Max(0, shortfall - proceeds);

            if (shortfall > 0)
            {
                footerLbl.Text = remaining > 0
                    ? $"Selected: +{BoardView.ActiveCurrencySymbol}{proceeds} (new balance: {BoardView.ActiveCurrencySymbol}{newBalance} — shortfall: {BoardView.ActiveCurrencySymbol}{remaining})"
                    : $"Selected: +{BoardView.ActiveCurrencySymbol}{proceeds} (new balance: {BoardView.ActiveCurrencySymbol}{newBalance} — covered!)";
                footerLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(
                        remaining > 0 ? Terminal.Gui.Drawing.Color.BrightRed : Terminal.Gui.Drawing.Color.BrightGreen,
                        bg)));
            }
            else
            {
                footerLbl.Text = $"Selected: +{BoardView.ActiveCurrencySymbol}{proceeds} (new balance: {BoardView.ActiveCurrencySymbol}{newBalance})";
            }

            var map = new Dictionary<int, Terminal.Gui.Drawing.Color>();
            for (var i = 0; i < raiseActions.Count; i++)
            {
                if (selectedCounts[i] > 0)
                {
                    var pos = ActionPos(raiseActions[i]);
                    if (pos >= 0)
                        map[pos] = Terminal.Gui.Drawing.Color.BrightYellow;
                }
            }
            onHighlightChanged?.Invoke(map);
        }

        string FormatRowText(int idx)
        {
            var a = raiseActions[idx];
            var count = selectedCounts[idx];
            var houses = houseCounts[idx];
            var unitProceeds = ActionProceeds(a);
            if (a is GameAction.SellHouse)
            {
                if (count > houses)
                {
                    var total = StepProceeds(idx, count);
                    return $" {ActionName(a).PadRight(maxNameW)} [M]   (+{BoardView.ActiveCurrencySymbol}{total.ToString().PadLeft(maxAmtW)})";
                }
                var shownAmt = count > 0 ? count * unitProceeds : unitProceeds;
                var ea = count > 0 ? "" : " ea";
                return $" {ActionName(a).PadRight(maxNameW)} [{count}/{houses}] (+{BoardView.ActiveCurrencySymbol}{shownAmt.ToString().PadLeft(maxAmtW)}{ea})";
            }
            return $" {ActionName(a).PadRight(maxNameW)}       (+{BoardView.ActiveCurrencySymbol}{unitProceeds.ToString().PadLeft(maxAmtW)})";
        }

        var rowLabels = new Label[raiseActions.Count];

        for (var i = 0; i < raiseActions.Count; i++)
        {
            var idx = i;
            var max = maxCounts[idx];
            var initialText = FormatRowText(idx);
            var posForColor = ActionPos(raiseActions[idx]);
            var grpForColor = posForColor >= 0 && posForColor < view.Tiles.Count ? view.Tiles[posForColor].ColorGroup : ColorGroup.None;
            var checkFg = grpForColor != ColorGroup.None ? BoardView.GetGroupAccentColor(grpForColor, normalAttr.Background) : normalAttr.Foreground;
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
                new Terminal.Gui.Drawing.Attribute(checkFg, normalAttr.Background)));
            rowChecks[idx] = checkLbl;
            content.Add(checkLbl);

            var lbl = new Label
            {
                X = 4,
                Y = rowY++,
                Width = initialText.Length,
                Height = 1,
                CanFocus = true,
                Text = initialText,
            };
            rowLabels[idx] = lbl;

            void SetCount(int next)
            {
                var clamped = Math.Clamp(next, 0, max);
                selectedCounts[idx] = clamped;

                // Enforce Monopoly's even-selling rule across same ColorGroup siblings
                if (raiseActions[idx] is GameAction.SellHouse sh)
                {
                    var group = view.Tiles[sh.Position].ColorGroup;
                    if (group != ColorGroup.None)
                    {
                        var myRem = Math.Max(0, houseCounts[idx] - selectedCounts[idx]);
                        for (var j = 0; j < raiseActions.Count; j++)
                        {
                            if (j == idx || raiseActions[j] is not GameAction.SellHouse sibling) continue;
                            if (view.Tiles[sibling.Position].ColorGroup != group) continue;

                            var sibRem = Math.Max(0, houseCounts[j] - selectedCounts[j]);
                            if (sibRem > myRem + 1)
                                selectedCounts[j] = Math.Clamp(houseCounts[j] - (myRem + 1), 0, maxCounts[j]);
                            else if (sibRem < myRem - 1)
                                selectedCounts[j] = Math.Clamp(houseCounts[j] - (myRem - 1), 0, maxCounts[j]);

                            rowLabels[j].Text = FormatRowText(j);
                        }
                    }
                }

                lbl.Text = FormatRowText(idx);
                RefreshFooterAndHighlights();
            }

            lbl.MouseEvent += (_, e) =>
            {
                if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                {
                    SetCount(selectedCounts[idx] < max ? selectedCounts[idx] + 1 : 0);
                    e.Handled = true;
                }
            };
            lbl.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight)
                {
                    if (raiseActions[idx] is GameAction.SellHouse sh && view.Tiles[sh.Position].ColorGroup != ColorGroup.None)
                    {
                        var group = view.Tiles[sh.Position].ColorGroup;
                        var lagging = -1;
                        for (var j = 0; j < raiseActions.Count; j++)
                        {
                            if (j == idx || raiseActions[j] is not GameAction.SellHouse sib) continue;
                            if (view.Tiles[sib.Position].ColorGroup != group) continue;
                            if (selectedCounts[j] < selectedCounts[idx] && selectedCounts[j] < maxCounts[j])
                            {
                                lagging = j;
                                break;
                            }
                        }

                        if (lagging >= 0)
                        {
                            selectedCounts[lagging]++;
                            rowLabels[lagging].Text = FormatRowText(lagging);
                            RefreshFooterAndHighlights();
                            e.Handled = true;
                            return;
                        }
                    }

                    SetCount(selectedCounts[idx] + 1);
                    e.Handled = true;
                }
                else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
                {
                    if (raiseActions[idx] is GameAction.SellHouse sh && view.Tiles[sh.Position].ColorGroup != ColorGroup.None)
                    {
                        var group = view.Tiles[sh.Position].ColorGroup;
                        var ahead = -1;
                        for (var j = 0; j < raiseActions.Count; j++)
                        {
                            if (j == idx || raiseActions[j] is not GameAction.SellHouse sib) continue;
                            if (view.Tiles[sib.Position].ColorGroup != group) continue;
                            if (selectedCounts[j] > selectedCounts[idx] && selectedCounts[j] > 0)
                            {
                                ahead = j;
                                break;
                            }
                        }

                        if (ahead >= 0)
                        {
                            selectedCounts[ahead]--;
                            rowLabels[ahead].Text = FormatRowText(ahead);
                            RefreshFooterAndHighlights();
                            e.Handled = true;
                            return;
                        }
                    }

                    SetCount(selectedCounts[idx] - 1);
                    e.Handled = true;
                }
                else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                {
                    SetCount(selectedCounts[idx] == 0 ? 1 : 0);
                    e.Handled = true;
                }
            };
            lbl.HasFocusChanged += (_, e) =>
            {
                if (e.NewValue)
                    UpdateKeyHint(idx);
                RefreshFooterAndHighlights();
            };
            content.Add(lbl);
            if (raiseActions[idx] is GameAction.SellHouse sh)
            {
                var updateShims = AddHouseIconWithShims(
                    dialog,
                    iconX: 11,
                    y: lbl.Y,
                    group: view.Tiles[sh.Position].ColorGroup,
                    isFocused: () => lbl.HasFocus,
                    getNormalBg: () => normalAttr.Background,
                    getFocusBg: () => normalAttr.Foreground,
                    container: content);
                lbl.HasFocusChanged += (_, _) => updateShims();
            }
        }

        rowY++;
        footerLbl.Y = rowY++;
        content.Add(footerLbl);
        hintContainer.Y = rowY++;
        content.Add(hintContainer);
        UpdateKeyHint(0);
        RefreshFooterAndHighlights();

        if (bankruptAction is not null)
        {
            var bankruptBtn = new Button { Text = "Bankrupt" };
            bankruptBtn.Accepting += (_, e) =>
            {
                onSelected(bankruptAction);
                dialog.RequestStop();
                e.Handled = true;
            };
            dialog.AddButton(bankruptBtn);
        }

        var confirmBtn = new Button { Text = "Confirm", IsDefault = true };
        confirmBtn.Accepting += (_, e) =>
        {
            var batch = new List<GameAction>();
            var maxHousesToSell = 0;
            for (var i = 0; i < raiseActions.Count; i++)
            {
                if (raiseActions[i] is GameAction.SellHouse sh)
                {
                    var housesHere = view.Properties.FirstOrDefault(p => p.Position == sh.Position)?.Houses ?? 0;
                    var sellCount = Math.Min(selectedCounts[i], housesHere);
                    if (sellCount > maxHousesToSell)
                        maxHousesToSell = sellCount;
                }
            }
            for (var r = 0; r < maxHousesToSell; r++)
            {
                for (var i = 0; i < raiseActions.Count; i++)
                {
                    if (raiseActions[i] is GameAction.SellHouse sh)
                    {
                        var housesHere = view.Properties.FirstOrDefault(p => p.Position == sh.Position)?.Houses ?? 0;
                        if (Math.Min(selectedCounts[i], housesHere) > r)
                            batch.Add(sh);
                    }
                }
            }
            for (var i = 0; i < raiseActions.Count; i++)
            {
                if (selectedCounts[i] <= 0) continue;
                if (raiseActions[i] is GameAction.MortgageProperty mp)
                    batch.Add(mp);
                else if (raiseActions[i] is GameAction.SellHouse sh)
                {
                    var housesHere = view.Properties.FirstOrDefault(p => p.Position == sh.Position)?.Houses ?? 0;
                    if (selectedCounts[i] > housesHere)
                        batch.Add(new GameAction.MortgageProperty(sh.Position));
                }
            }

            if (batch.Count == 0)
            {
                if (bankruptAction is not null)
                    onSelected(bankruptAction);
            }
            else if (onBatchSelected is not null)
            {
                onBatchSelected(batch);
            }
            else
            {
                onSelected(batch[0]);
            }
            dialog.RequestStop();
            e.Handled = true;
        };

        // Bankrupt first, Confirm last so Enter confirms by default in Terminal.Gui 2.6
        dialog.AddButton(confirmBtn);

        if (content.SubViews.FirstOrDefault(v => v.CanFocus) is { } first)
            first.SetFocus();

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

}
