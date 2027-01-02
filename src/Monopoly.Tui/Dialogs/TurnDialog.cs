using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    private static (Dialog Dialog, ListView List) CreateTurnDialog(
        GameView view,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyDictionary<int, Terminal.Gui.Drawing.Color>>? onHighlightChanged = null)
    {
        var me = (BoardView.LocalPlayerId.HasValue
                ? view.Players.FirstOrDefault(p => p.Id == BoardView.LocalPlayerId.Value)
                : null)
            ?? view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var myName = me?.Name ?? "Player";

        var menuActions = actions
            .Where(a => a is not GameAction.EndTurnManagement and not GameAction.DeclareBankruptcy)
            .ToList();

        var dialog = new Dialog
        {
            Title = $" Your Turn — {myName} ",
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
        if (me is not null)
        {
            var cashLbl = new Label
            {
                X = 1,
                Y = rowY++,
                Width = Dim.Fill(1),
                Height = 1,
                Text = $"Cash: {BoardView.ActiveCurrencySymbol}{me.Cash}  |  Worth: {BoardView.ActiveCurrencySymbol}{view.GetNetWorth(me)}",
            };
            cashLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));
            content.Add(cashLbl);
            rowY++;
        }

        if (menuActions.Count == 0)
        {
            var noneLbl = new Label
            {
                X = 1,
                Y = rowY++,
                Width = Dim.Fill(1),
                Height = 1,
                Text = "No management actions available.",
            };
            noneLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));
            content.Add(noneLbl);
        }
        else
        {
            foreach (var action in menuActions)
            {
                var labelText = DescribeAction(action, view);
                var lbl = new Label
                {
                    X = 2,
                    Y = rowY++,
                    Width = Dim.Fill(2),
                    Height = 1,
                    CanFocus = true,
                    Text = $"▸ {labelText}",
                };

                void HighlightAction()
                {
                    int? pos = action switch
                    {
                        GameAction.BuildHouse b => b.Position,
                        GameAction.SellHouse s => s.Position,
                        GameAction.MortgageProperty m => m.Position,
                        GameAction.UnmortgageProperty u => u.Position,
                        _ => null,
                    };
                    var map = new Dictionary<int, Terminal.Gui.Drawing.Color>();
                    if (pos is { } p)
                        map[p] = Terminal.Gui.Drawing.Color.BrightCyan;
                    onHighlightChanged?.Invoke(map);
                }

                lbl.HasFocusChanged += (_, e) =>
                {
                    if (e.NewValue)
                        HighlightAction();
                };
                lbl.MouseEvent += (_, e) =>
                {
                    if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                    {
                        onSelected(action);
                        dialog.RequestStop();
                        e.Handled = true;
                    }
                };
                lbl.KeyDown += (_, e) =>
                {
                    if (e.KeyCode is Terminal.Gui.Drivers.KeyCode.Enter or Terminal.Gui.Drivers.KeyCode.Space)
                    {
                        onSelected(action);
                        dialog.RequestStop();
                        e.Handled = true;
                    }
                };
                content.Add(lbl);
            }
        }

        if (actions.OfType<GameAction.DeclareBankruptcy>().FirstOrDefault() is { } bankrupt)
        {
            var bankruptBtn = new Button { Text = "Bankrupt" };
            bankruptBtn.Accepting += (_, e) =>
            {
                onSelected(bankrupt);
                dialog.RequestStop();
                e.Handled = true;
            };
            dialog.AddButton(bankruptBtn);
        }

        var endAction = actions.OfType<GameAction.EndTurnManagement>().First();
        var endBtn = new Button { Text = "End Turn", IsDefault = true };
        endBtn.Accepting += (_, e) =>
        {
            onSelected(endAction);
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(endBtn);

        if (content.SubViews.FirstOrDefault(v => v.CanFocus) is { } first)
            first.SetFocus();

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

    private static (Pos X, Pos Y) ComputeDialogPos(int minTop, int estimatedHeight = 12)
    {
        if (minTop <= 0)
            return (Pos.Center(), Pos.Center());
        var (bx, by) = BoardView.BoardOrigin;
        var y = Math.Max(by + 1, Math.Min(by + minTop + 1, by + 33 - estimatedHeight));
        return (bx + 14, y);
    }

    private static void ApplyDialogPos(Dialog dialog, int minTop, int estimatedHeight = 12)
    {
        var (x, y) = ComputeDialogPos(minTop, estimatedHeight);
        dialog.X = x;
        dialog.Y = y;
    }

    private static void AddGroupGutters(
        View target,
        Pos y,
        ColorGroup group,
        Terminal.Gui.Drawing.Color bg,
        int leftX = 1,
        Pos? rightX = null)
    {
        if (group == ColorGroup.None)
            return;
        var (gBg, _) = BoardView.GetGroupColors(group);
        var sc = new Terminal.Gui.Drawing.Scheme(new Terminal.Gui.Drawing.Attribute(gBg, bg));

        var leftLbl = new Label
        {
            X = leftX,
            Y = y,
            Width = 1,
            Height = 1,
            CanFocus = false,
            Text = "┃",
        };
        leftLbl.SetScheme(sc);

        var rightLbl = new Label
        {
            X = rightX ?? Pos.AnchorEnd(2),
            Y = y,
            Width = 1,
            Height = 1,
            CanFocus = false,
            Text = "┃",
        };
        rightLbl.SetScheme(sc);

        target.Add(leftLbl, rightLbl);
    }

    private static Action AddHouseIconWithShims(
        Dialog dialog,
        int iconX,
        Pos y,
        ColorGroup group,
        Func<bool> isFocused,
        Func<Terminal.Gui.Drawing.Color> getNormalBg,
        Func<Terminal.Gui.Drawing.Color> getFocusBg,
        View? container = null)
    {
        // Intentionally disabled: Terminal.Gui 2.6 overlay Labels cannot match the focused row's
        // resolved theme background color across terminal themes. Keeping the signature so color
        // icons can be reinstated once TUI rendering supports per-cell foreground styling.
        return () => { };
    }

}
