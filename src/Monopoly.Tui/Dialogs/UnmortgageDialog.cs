using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    public static Dialog CreateUnmortgageDialog(
        GameView view,
        IReadOnlyList<GameAction.UnmortgageProperty> unmortgageActions,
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
        var positions = unmortgageActions.Select(a => a.Position).Distinct().OrderBy(p => p).ToList();
        var maxNameW = positions.Count > 0 ? positions.Max(p => view.Tiles[p].Name.Length) : 10;
        var selected = new HashSet<int>();

        int UnmortgageCost(int pos) => (int)Math.Ceiling(view.Tiles[pos].MortgageValue * 1.1);
        int TotalCost() => selected.Sum(UnmortgageCost);

        var dialog = new Dialog
        {
            Title = " Unmortgage Properties ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 60,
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
            return $" Unmortgage {tile.Name.PadRight(maxNameW)} (-{BoardView.ActiveCurrencySymbol}{UnmortgageCost(pos),3})";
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

        var confirmBtn = new Button { Text = "Confirm", IsDefault = true };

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
            var cost = TotalCost();
            var remaining = cash - cost;
            var color = cost == 0
                ? Terminal.Gui.Drawing.Color.Gray
                : remaining < 0
                    ? Terminal.Gui.Drawing.Color.BrightRed
                    : Terminal.Gui.Drawing.Color.BrightGreen;
            var sign = cost > 0 ? "-" : "";
            var remSign = remaining < 0 ? "-" : "";
            footerLbl.Text = $"Selected: {sign}{BoardView.ActiveCurrencySymbol}{cost} (new balance: {remSign}{BoardView.ActiveCurrencySymbol}{Math.Abs(remaining)})";
            footerLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(color, bg)));
            footerLbl.SetNeedsDraw();
            confirmBtn.Text = remaining < 0 ? "Can't afford" : "Confirm";
            confirmBtn.Enabled = remaining >= 0;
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
                else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Enter && cash - TotalCost() < 0)
                {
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


        confirmBtn.Accepting += (_, e) =>
        {
            if (cash - TotalCost() < 0)
            {
                e.Handled = true;
                return;
            }
            if (selected.Count > 0)
            {
                var batch = positions.Where(selected.Contains).Select(p => (GameAction)new GameAction.UnmortgageProperty(p)).ToList();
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

        dialog.Accepting += (_, e) =>
        {
            if (cash - TotalCost() < 0)
                e.Handled = true;
        };

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Enter && cash - TotalCost() < 0)
            {
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                dialog.RequestStop();
                e.Handled = true;
            }
        };

        if (positions.Count > 0 && rowLabels.TryGetValue(positions[0], out var first))
            first.SetFocus();

        return dialog;
    }

    public sealed record OnlineRoomSettings(
        [property: ConfigSetting("online", "room_name", null, "Default room name when creating an online game.")]
        string? RoomName = null,
        [property: ConfigSetting("online", "max_players", 4, "Maximum number of players in the room (2-5).")]
        int MaxPlayers = 4,
        [property: ConfigSetting("online", "bot_count", 1, "Number of bots to fill empty seats (0-4).")]
        int BotCount = 1,
        [property: ConfigSetting("online", "min_rank", 0, "Minimum player rank required to join.")]
        int MinRank = 0,
        [property: ConfigSetting("online", "auction_on_decline", null, "Start an auction when a player declines to buy a property.")]
        bool? AuctionOnDecline = null,
        [property: ConfigSetting("online", "double_go_on_landing", null, "Award double salary for landing exactly on GO.")]
        bool? DoubleGoOnLanding = null,
        [property: ConfigSetting("online", "free_parking_pot", null, "Collect taxes and fines in Free Parking pot.")]
        bool? FreeParkingPot = null,
        [property: ConfigSetting("online", "bot_personas", null, "Comma-separated bot persona names for online rooms.", typeof(BotPersonaKind))]
        string[]? BotPersonas = null);

    public sealed record GameSettings(
        [property: ConfigSetting("offline", "human_players", 1, "Number of local human players (1-5).")]
        int HumanPlayers = 1,
        [property: ConfigSetting("offline", "bot_players", 3, "Number of bot players in offline games (0-5).")]
        int BotPlayers = 3,
        [property: ConfigSetting("offline", "auction_on_decline", false, "Start an auction when a player declines to buy a property.")]
        bool AuctionOnDecline = false,
        [property: ConfigSetting("offline", "double_go_on_landing", false, "Award double salary for landing exactly on GO.")]
        bool DoubleGoOnLanding = false,
        [property: ConfigSetting("offline", "free_parking_pot", true, "Collect taxes and fines in Free Parking pot.")]
        bool FreeParkingPot = true,
        [property: ConfigSetting("global", "render_delay_ms", 150, "Delay between animated events in milliseconds.")]
        int RenderDelayMs = 150,
        [property: ConfigSetting("global", "human_player_name", null, "Display name for the local human player.")]
        string[]? HumanNames = null,
        [property: ConfigSetting("global", "theme", null, "Color theme name.")]
        string? Theme = null,
        [property: ConfigSetting("global", "alignment", "Top Left", "Board alignment.", typeof(BoardAlignment))]
        string? Alignment = null,
        [property: ConfigSetting("offline", "bot_personas", null, "Comma-separated bot persona names for offline games.", typeof(BotPersonaKind))]
        string[]? BotPersonas = null,
        OnlineRoomSettings? OnlineRoom = null,
        [property: ConfigSetting("global", "edition", "uk", "Board edition code (uk, us, fr, de, lt, ch).")]
        string Edition = "uk",
        [property: ConfigSetting("online", "min_humans_for_timeout", 2, "Minimum human players required before action timeouts are enforced.")]
        int MinHumansForTimeout = 2);

}
