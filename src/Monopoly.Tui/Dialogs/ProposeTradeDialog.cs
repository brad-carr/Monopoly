using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    public static (Dialog Dialog, ListView List) CreateProposeTradeDialog(
        GameView view,
        GameAction.ProposeTrade seed,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyDictionary<int, Terminal.Gui.Drawing.Color>>? onHighlightChanged = null,
        string? rejectionMessage = null,
        bool keepOpenOnSubmit = false,
        Action<string>? onStepChanged = null)
    {
        var opponents = view.Players
            .Where(p => p.Id != view.CurrentPlayerId && !p.IsBankrupt && p.Type == AccountType.Player)
            .ToList();
        var me = (BoardView.LocalPlayerId.HasValue
                ? view.Players.FirstOrDefault(p => p.Id == BoardView.LocalPlayerId.Value)
                : null)
            ?? view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var target = view.Players.FirstOrDefault(p => p.Id == seed.TargetPlayerId) ?? opponents.FirstOrDefault();
        var targetId = target?.Id ?? seed.TargetPlayerId;
        var myName = me?.Name ?? "You";
        if (me is not null && BoardView.LocalPlayerId.HasValue && me.Id == BoardView.LocalPlayerId.Value)
            myName = $"{myName} (me)";
        var targetName = target?.Name ?? "Opponent";

        var myProps = me?.OwnedPositions.Where(view.IsTradeable).OrderBy(p => p).ToList() ?? [];
        var theirProps = target?.OwnedPositions.Where(view.IsTradeable).OrderBy(p => p).ToList() ?? [];

        var allTradePos = myProps.Concat(theirProps).ToList();
        var maxNameWidth = allTradePos.Count > 0 ? allTradePos.Max(p => view.Tiles[p].Name.Length) : 0;
        var maxPriceWidth = allTradePos.Count > 0 ? allTradePos.Max(p => view.Tiles[p].Price.ToString().Length) : 0;

        string FormatPropLabel(int pos)
        {
            var tile = view.Tiles[pos];
            return $" {tile.Name.PadRight(maxNameWidth)} ({BoardView.ActiveCurrencySymbol}{tile.Price.ToString().PadLeft(maxPriceWidth)})";
        }

        var selectedOffer = rejectionMessage is not null ? new HashSet<int>(seed.OfferedPositions) : new HashSet<int>();
        var selectedRequest = rejectionMessage is not null ? new HashSet<int>(seed.RequestedPositions) : new HashSet<int>();
        var offeredCash = rejectionMessage is not null ? seed.OfferedCash : 0;
        var requestedCash = rejectionMessage is not null ? seed.RequestedCash : 0;
        var cashError = "";
        var focusRequestField = false;
        var step = rejectionMessage is not null ? 2 : opponents.Count > 1 ? -1 : 0; // -1 = Opponent, 0 = Offer, 1 = Request, 2 = Cash, 3 = Confirm

        Action<string>? dialogTitleUpdate = null;

        void SetTarget(AccountSnapshot chosen)
        {
            if (chosen.Id == targetId)
                return;
            target = chosen;
            targetId = chosen.Id;
            targetName = chosen.Name;
            theirProps = target.OwnedPositions.Where(view.IsTradeable).OrderBy(p => p).ToList();
            allTradePos = myProps.Concat(theirProps).ToList();
            maxNameWidth = allTradePos.Count > 0 ? allTradePos.Max(p => view.Tiles[p].Name.Length) : 0;
            maxPriceWidth = allTradePos.Count > 0 ? allTradePos.Max(p => view.Tiles[p].Price.ToString().Length) : 0;
            selectedRequest.Clear();
            requestedCash = 0;
            cashError = "";
            dialogTitleUpdate?.Invoke($" Propose Trade with {targetName} ");
        }

        ListView? partnerList = null;

        var dialog = new Dialog
        {
            Title = step == -1 ? " Propose Trade " : $" Propose Trade with {targetName} ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 68,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 6),
        };
        dialogTitleUpdate = t => dialog.Title = t;
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var normalAttr = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal);
        var bg = normalAttr.Background;
        var recentBids = new List<string>();

        var contentContainer = new View
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Auto(DimAutoStyle.Content),
            CanFocus = true,
        };
        dialog.Add(contentContainer);

        var cancelAction = actions.FirstOrDefault(a => a is GameAction.EndTurnManagement) ?? actions[^1];

        var backBtn = new Button { Text = "Back" };
        var nextBtn = new Button { Text = "Next", IsDefault = true };
        var cancelBtn = new Button { Text = "Cancel" };

        void UpdateHighlights()
        {
            var map = new Dictionary<int, Terminal.Gui.Drawing.Color>();
            foreach (var p in selectedOffer)
                map[p] = Terminal.Gui.Drawing.Color.BrightRed;
            foreach (var p in selectedRequest)
                map[p] = Terminal.Gui.Drawing.Color.BrightGreen;
            onHighlightChanged?.Invoke(map);
        }

        Label? deltaLbl = null;

        void UpdateDelta()
        {
            if (deltaLbl is null)
                return;
            var paid = offeredCash + selectedOffer.Sum(p => view.Tiles[p].Price);
            var received = requestedCash + selectedRequest.Sum(p => view.Tiles[p].Price);
            var net = received - paid;
            var pct = paid > 0 ? $" / {(net >= 0 ? "+" : "")}{(int)Math.Round(net * 100.0 / paid)}%" : "";
            var deltaColor = net > 0
                ? Terminal.Gui.Drawing.Color.BrightGreen
                : net < 0
                    ? Terminal.Gui.Drawing.Color.BrightRed
                    : Terminal.Gui.Drawing.Color.Gray;
            deltaLbl.Text = $"Total: {BoardView.ActiveCurrencySymbol}{paid} paid vs {BoardView.ActiveCurrencySymbol}{received} received ({(net >= 0 ? "+" : "-")}{BoardView.ActiveCurrencySymbol}{Math.Abs(net)}{pct} to you)";
            deltaLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(deltaColor, bg)));
            deltaLbl.SetNeedsDraw();
        }

        void RenderStep()
        {
            onStepChanged?.Invoke(step switch
            {
                -1 => "choosing trade partner",
                0 => "selecting offer",
                1 => "selecting request",
                2 => "setting cash",
                3 => "confirming trade",
                _ => "composing trade",
            });
            contentContainer.RemoveAll();
            var rowY = 0;

            void AddSeg(string text, Terminal.Gui.Drawing.Color fg, Terminal.Gui.Drawing.Color? rowBg = null, int x = 1)
            {
                var lbl = new Label
                {
                    X = x,
                    Y = rowY,
                    Width = text.Length,
                    Height = 1,
                    Text = text,
                };
                lbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(fg, rowBg ?? bg)));
                contentContainer.Add(lbl);
            }

            // Breadcrumb row
            string[] crumbs = ["Offer", "Request", "Cash", "Confirm"];
            var bx = 1;
            var isPartnerStep = step == -1;
            AddSeg(
                " Opponent ",
                isPartnerStep ? Terminal.Gui.Drawing.Color.Black : Terminal.Gui.Drawing.Color.White,
                isPartnerStep ? Terminal.Gui.Drawing.Color.BrightCyan : new Terminal.Gui.Drawing.Color(49, 50, 68),
                bx);
            bx += "Opponent".Length + 2;
            for (var i = 0; i < crumbs.Length; i++)
            {
                AddSeg(" ▸ ", Terminal.Gui.Drawing.Color.Gray, bg, bx);
                bx += 3;
                var isCurrent = i == step;
                AddSeg(
                    $" {crumbs[i]} ",
                    isCurrent ? Terminal.Gui.Drawing.Color.Black : Terminal.Gui.Drawing.Color.Gray,
                    isCurrent ? Terminal.Gui.Drawing.Color.BrightCyan : bg,
                    bx);
                bx += crumbs[i].Length + 2;
            }
            rowY += 2;

            if (!string.IsNullOrEmpty(rejectionMessage))
            {
                var rejText = $"⚠ {rejectionMessage}";
                var rejLbl = new Label
                {
                    X = 1,
                    Y = rowY,
                    Width = rejText.Length,
                    Height = 1,
                    Text = rejText,
                };
                rejLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.BrightRed, bg, Terminal.Gui.Drawing.TextStyle.Italic)));
                contentContainer.Add(rejLbl);
                rowY += 2;
            }

            if (step == -1)
            {
                dialog.Title = " Propose Trade — Choose Partner ";
                var anyBot = opponents.Any(o => o.Name.EndsWith(" 🤖", StringComparison.Ordinal));
                var maxOppName = opponents.Max(o => (o.Name.EndsWith(" 🤖", StringComparison.Ordinal) ? o.Name[..^" 🤖".Length] : o.Name).Length);
                var maxOppCash = opponents.Max(o => o.Cash.ToString().Length);
                var items = new System.Collections.ObjectModel.ObservableCollection<string>(
                    opponents.Select(o =>
                    {
                        var isBot = o.Name.EndsWith(" 🤖", StringComparison.Ordinal);
                        var clean = isBot ? o.Name[..^" 🤖".Length] : o.Name;
                        var botCol = anyBot ? (isBot ? " 🤖" : "   ") : "";
                        return $" {clean.PadRight(maxOppName)}{botCol}  ({BoardView.ActiveCurrencySymbol}{o.Cash.ToString().PadLeft(maxOppCash)})";
                    }));
                var initialIdx = Math.Max(0, opponents.FindIndex(o => o.Id == targetId));
                partnerList = new ListView
                {
                    X = 2,
                    Y = rowY,
                    Width = Dim.Fill(2),
                    Height = Math.Max(1, opponents.Count),
                    Source = new ListWrapper<string>(items),
                    CanFocus = true,
                    SelectedItem = initialIdx,
                };
                partnerList.Accepting += (_, e) =>
                {
                    Advance();
                    e.Handled = true;
                };
                contentContainer.Add(partnerList);
                rowY += Math.Max(1, opponents.Count) + 1;
                partnerList.SetFocus();
                backBtn.Visible = true;
                backBtn.Enabled = false;
                nextBtn.Text = "Next";
                return;
            }
            else
            {
                dialog.Title = $" Propose Trade with {targetName} ";
                backBtn.Visible = true;
            }

            void AddToggleRow(int pos, HashSet<int> selectedSet)
            {
                var suffix = FormatPropLabel(pos);
                var isChecked = selectedSet.Contains(pos);
                var rowColor = view.Tiles[pos].ColorGroup;
                var checkFg = rowColor != ColorGroup.None
                    ? BoardView.GetGroupAccentColor(rowColor, bg)
                    : normalAttr.Foreground;
                var checkLbl = new Label
                {
                    X = 2,
                    Y = rowY,
                    Width = 3,
                    Height = 1,
                    CanFocus = false,
                    Text = isChecked ? "[x]" : "[ ]",
                };
                checkLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(checkFg, bg)));
                contentContainer.Add(checkLbl);

                var lbl = new Label
                {
                    X = 5,
                    Y = rowY++,
                    Width = suffix.Length,
                    Height = 1,
                    CanFocus = true,
                    Text = suffix,
                };

                void Toggle()
                {
                    if (selectedSet.Add(pos))
                        checkLbl.Text = "[x]";
                    else
                    {
                        selectedSet.Remove(pos);
                        checkLbl.Text = "[ ]";
                    }
                    checkLbl.SetNeedsDraw();
                    UpdateHighlights();
                    UpdateDelta();
                }

                lbl.MouseEvent += (_, e) =>
                {
                    if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                    {
                        Toggle();
                        e.Handled = true;
                    }
                };
                lbl.KeyDown += (_, e) =>
                {
                    if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                    {
                        Toggle();
                        e.Handled = true;
                    }
                    else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Enter)
                    {
                        Advance();
                        e.Handled = true;
                    }
                };
                lbl.HasFocusChanged += (_, _) => UpdateHighlights();
                contentContainer.Add(lbl);
            }

            if (step == 0)
            {
                AddSeg("Select properties to offer:", normalAttr.Foreground);
                rowY++;
                if (myProps.Count == 0)
                {
                    AddSeg(" (none available)", Terminal.Gui.Drawing.Color.Gray);
                    rowY++;
                    nextBtn.SetFocus();
                }
                else
                {
                    foreach (var pos in myProps)
                        AddToggleRow(pos, selectedOffer);
                }
            }
            else if (step == 1)
            {
                AddSeg($"Select properties to request from {targetName}:", normalAttr.Foreground);
                rowY++;
                if (theirProps.Count == 0)
                {
                    AddSeg(" (none available)", Terminal.Gui.Drawing.Color.Gray);
                    rowY++;
                    nextBtn.SetFocus();
                }
                else
                {
                    foreach (var pos in theirProps)
                        AddToggleRow(pos, selectedRequest);
                }
            }
            else if (step == 2)
            {
                void AttachNumericFilter(TextField field, Action<int> onValue)
                {
                    field.KeyDown += (_, e) =>
                    {
                        if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Enter)
                        {
                            Advance();
                            e.Handled = true;
                            return;
                        }
                        if (e.KeyCode is >= Terminal.Gui.Drivers.KeyCode.A and <= Terminal.Gui.Drivers.KeyCode.Z)
                        {
                            e.Handled = true;
                            return;
                        }
                    };
                    field.TextChanged += (_, _) =>
                    {
                        var digits = new string(field.Text.Where(char.IsAsciiDigit).ToArray());
                        if (digits.Length > 5)
                            digits = digits[..5];
                        if (digits != field.Text)
                        {
                            field.Text = digits;
                            return;
                        }
                        onValue(int.TryParse(digits, out var val) && val >= 0 ? val : 0);
                    };
                }

                AddSeg($"Cash offer ({BoardView.ActiveCurrencySymbol}):", normalAttr.Foreground);
                var offerField = new TextField
                {
                    X = 20,
                    Y = rowY,
                    Width = 7,
                    Text = offeredCash > 0 ? offeredCash.ToString() : "0",
                };
                AttachNumericFilter(offerField, val =>
                {
                    offeredCash = val;
                    UpdateDelta();
                });
                contentContainer.Add(offerField);
                AddSeg($"(max {BoardView.ActiveCurrencySymbol}{me?.Cash ?? 0})", Terminal.Gui.Drawing.Color.Gray, bg, 29);
                rowY += 2;

                AddSeg($"Cash request ({BoardView.ActiveCurrencySymbol}):", normalAttr.Foreground);
                var reqField = new TextField
                {
                    X = 20,
                    Y = rowY,
                    Width = 7,
                    Text = requestedCash > 0 ? requestedCash.ToString() : "0",
                };
                AttachNumericFilter(reqField, val =>
                {
                    requestedCash = val;
                    UpdateDelta();
                });
                contentContainer.Add(reqField);
                AddSeg($"(max {BoardView.ActiveCurrencySymbol}{target?.Cash ?? 0})", Terminal.Gui.Drawing.Color.Gray, bg, 29);
                rowY++;

                if (!string.IsNullOrEmpty(cashError))
                {
                    rowY++;
                    AddSeg(cashError, Terminal.Gui.Drawing.Color.BrightRed);
                    rowY++;
                }
            }
            else
            {
                var allConfirmProps = selectedOffer.Concat(selectedRequest).ToList();
                var confirmNameW = allConfirmProps.Count > 0
                    ? Math.Max(4, allConfirmProps.Max(p => view.Tiles[p].Name.Length))
                    : 4;
                var allAmounts = new List<int>();
                if (offeredCash > 0) allAmounts.Add(offeredCash);
                if (requestedCash > 0) allAmounts.Add(requestedCash);
                foreach (var p in allConfirmProps) allAmounts.Add(view.Tiles[p].Price);
                var confirmPriceW = allAmounts.Count > 0 ? allAmounts.Max(a => a.ToString().Length) : 0;

                string FormatCashFlow(int amount) =>
                    $"{"Cash".PadRight(confirmNameW)} ({BoardView.ActiveCurrencySymbol}{amount.ToString().PadLeft(confirmPriceW)})";

                string FormatPropFlow(int pos)
                {
                    var tile = view.Tiles[pos];
                    return $"{tile.Name.PadRight(confirmNameW)} ({BoardView.ActiveCurrencySymbol}{tile.Price.ToString().PadLeft(confirmPriceW)})";
                }

                var flows = new List<(string Arrow, string Item, Terminal.Gui.Drawing.Color Color)>();
                if (offeredCash > 0)
                    flows.Add(("──►", FormatCashFlow(offeredCash), Terminal.Gui.Drawing.Color.BrightRed));
                foreach (var pos in selectedOffer)
                    flows.Add(("──►", FormatPropFlow(pos), Terminal.Gui.Drawing.Color.BrightRed));
                if (requestedCash > 0)
                    flows.Add(("◄──", FormatCashFlow(requestedCash), Terminal.Gui.Drawing.Color.BrightGreen));
                foreach (var pos in selectedRequest)
                    flows.Add(("◄──", FormatPropFlow(pos), Terminal.Gui.Drawing.Color.BrightGreen));

                if (flows.Count == 0)
                {
                    AddSeg("(No properties or cash selected)", Terminal.Gui.Drawing.Color.Gray);
                    rowY++;
                }
                else
                {
                    var maxItemWidth = flows.Max(f => f.Item.Length);
                    foreach (var (arrow, item, color) in flows)
                    {
                        var leftPad = (maxItemWidth - item.Length) / 2;
                        var centered = new string(' ', leftPad) + item + new string(' ', maxItemWidth - item.Length - leftPad);
                        AddSeg($"{myName}  {arrow}  {centered}  {arrow}  {targetName}", color);
                        rowY++;
                    }
                }

                rowY++;
                var paid = offeredCash + selectedOffer.Sum(p => view.Tiles[p].Price);
                var received = requestedCash + selectedRequest.Sum(p => view.Tiles[p].Price);
                var net = received - paid;
                var pct = paid > 0 ? $" / {(net >= 0 ? "+" : "")}{(int)Math.Round(net * 100.0 / paid)}%" : "";
                var prefix = $"Total: {BoardView.ActiveCurrencySymbol}{paid} paid vs {BoardView.ActiveCurrencySymbol}{received} received ";
                var delta = $"({(net >= 0 ? "+" : "-")}{BoardView.ActiveCurrencySymbol}{Math.Abs(net)}{pct} to you)";
                AddSeg(prefix, normalAttr.Foreground, bg, 1);
                AddSeg(delta, net > 0 ? Terminal.Gui.Drawing.Color.BrightGreen : net < 0 ? Terminal.Gui.Drawing.Color.BrightRed : Terminal.Gui.Drawing.Color.Gray, bg, 1 + prefix.Length);
                rowY += 2;

                static IReadOnlyList<ColorGroup> GetPostTradeMonopolies(
                    GameView v,
                    AccountSnapshot player,
                    IReadOnlyCollection<int> gained,
                    IReadOnlyCollection<int> lost)
                {
                    var before = player.OwnedPositions.ToHashSet();
                    var after = new HashSet<int>(before);
                    after.ExceptWith(lost);
                    after.UnionWith(gained);

                    return v.Tiles
                        .Where(t => t.ColorGroup != ColorGroup.None)
                        .GroupBy(t => t.ColorGroup)
                        .Where(g => !g.All(t => before.Contains(t.Position)) && g.All(t => after.Contains(t.Position)))
                        .Select(g => g.Key)
                        .ToList();
                }

                void AddMonopolySummary(string prefix, IReadOnlyList<ColorGroup> groups, Terminal.Gui.Drawing.Color textColor)
                {
                    if (groups.Count == 0)
                        return;
                    var col = 1;
                    AddSeg(prefix, textColor, bg, col);
                    col += prefix.Length;
                    for (var gi = 0; gi < groups.Count; gi++)
                    {
                        var (gBg, gFg) = BoardView.GetGroupColors(groups[gi]);
                        var pill = $" {groups[gi]} ";
                        AddSeg(pill, gFg, gBg, col);
                        col += pill.Length;
                        if (gi < groups.Count - 1)
                        {
                            AddSeg(" ", textColor, bg, col);
                            col++;
                        }
                    }
                    AddSeg(groups.Count == 1 ? " monopoly!" : " monopolies!", textColor, bg, col);
                    rowY++;
                }

                if (me is not null && selectedRequest.Count > 0)
                    AddMonopolySummary("★ Completes your ", GetPostTradeMonopolies(view, me, selectedRequest, selectedOffer), Terminal.Gui.Drawing.Color.BrightGreen);

                if (target is not null && selectedOffer.Count > 0)
                    AddMonopolySummary($"⚠ Gives {targetName} the ", GetPostTradeMonopolies(view, target, selectedOffer, selectedRequest), Terminal.Gui.Drawing.Color.BrightYellow);
            }

            backBtn.Enabled = step > 0;
            if (step >= 0 && step <= 2)
            {
                rowY++;
                deltaLbl = new Label
                {
                    X = 1,
                    Y = rowY++,
                    Width = Dim.Fill(1),
                    Height = 1,
                };
                contentContainer.Add(deltaLbl);
                UpdateDelta();
            }
            else
            {
                deltaLbl = null;
            }

            nextBtn.Text = step == 3 ? "Send Trade" : "Next";
            if (step == 3 && minTop > 0 && dialog.App?.Screen.Height is { } screenH && screenH > 0)
            {
                var estimatedHeight = rowY + 6;
                var maxTop = Math.Max(0, screenH - estimatedHeight - 1);
                if (maxTop < minTop + 1)
                    dialog.Y = maxTop;
            }
            contentContainer.SetNeedsLayout();
            contentContainer.SetNeedsDraw();
            dialog.SetNeedsLayout();
            dialog.SetNeedsDraw();
            if (step is 0 or 1 && contentContainer.SubViews.FirstOrDefault(v => v.CanFocus) is { } firstFocusable)
                firstFocusable.SetFocus();
            else if (step == 2)
            {
                var fields = contentContainer.SubViews.OfType<TextField>().ToList();
                var targetField = focusRequestField && fields.Count > 1 ? fields[1] : fields.FirstOrDefault();
                targetField?.SetFocus();
            }
        }

        backBtn.Accepting += (_, e) =>
        {
            if (step > 0)
            {
                step--;
                RenderStep();
            }
            e.Handled = true;
        };

        void Advance()
        {
            if (step == 2)
            {
                var maxOffer = me?.Cash ?? 0;
                var maxRequest = target?.Cash ?? 0;
                if (offeredCash > maxOffer)
                {
                    cashError = $"⚠ You only have {BoardView.ActiveCurrencySymbol}{maxOffer} cash to offer.";
                    focusRequestField = false;
                    RenderStep();
                    return;
                }
                if (requestedCash > maxRequest)
                {
                    cashError = $"⚠ {targetName} only has {BoardView.ActiveCurrencySymbol}{maxRequest} cash available.";
                    focusRequestField = true;
                    RenderStep();
                    return;
                }
                if (offeredCash > 0 && requestedCash > 0)
                {
                    cashError = "⚠ Enter cash on one side only (offer OR request).";
                    focusRequestField = false;
                    RenderStep();
                    return;
                }
                if (selectedOffer.Count == 0 && offeredCash == 0)
                {
                    cashError = "⚠ Offer at least one property or some cash.";
                    focusRequestField = false;
                    RenderStep();
                    return;
                }
                if (selectedRequest.Count == 0 && requestedCash == 0)
                {
                    cashError = $"⚠ Request at least one property or some cash from {targetName}.";
                    focusRequestField = true;
                    RenderStep();
                    return;
                }
                cashError = "";
                focusRequestField = false;
            }

            if (step == -1)
            {
                if (partnerList?.SelectedItem is { } idx && idx >= 0 && idx < opponents.Count)
                    SetTarget(opponents[idx]);
                step = 0;
                RenderStep();
                return;
            }

            if (step < 3)
            {
                step++;
                RenderStep();
            }
            else
            {
                onSelected(new GameAction.ProposeTrade(
                    targetId,
                    OfferedCash: offeredCash,
                    RequestedCash: requestedCash,
                    OfferedPositions: selectedOffer.ToList(),
                    RequestedPositions: selectedRequest.ToList()));
                if (keepOpenOnSubmit)
                {
                    dialog.RemoveAll();
                    dialog.Add(new Label
                    {
                        X = 1,
                        Y = 1,
                        Width = Dim.Fill(1),
                        Height = 1,
                        Text = $"Waiting for {targetName} to respond...",
                    });
                    dialog.Buttons = [];
                    dialog.SetNeedsLayout();
                    dialog.SetNeedsDraw();
                    return;
                }
                dialog.RequestStop();
            }
        }

        nextBtn.Accepting += (_, e) =>
        {
            Advance();
            e.Handled = true;
        };

        dialog.Accepting += (_, e) =>
        {
            Advance();
            e.Handled = true;
        };

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Enter)
            {
                Advance();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc && step > (opponents.Count > 1 ? -1 : 0))
            {
                step--;
                RenderStep();
                e.Handled = true;
            }
        };

        cancelBtn.Accepting += (_, e) =>
        {
            onSelected(cancelAction);
            dialog.RequestStop();
            e.Handled = true;
        };

        dialog.AddButton(cancelBtn);
        dialog.AddButton(backBtn);
        dialog.AddButton(nextBtn);

        RenderStep();

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

}
