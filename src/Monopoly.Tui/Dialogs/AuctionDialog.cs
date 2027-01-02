using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    private static (Dialog Dialog, ListView List) CreateAuctionDialog(
        GameView view,
        GameAction.PlaceBid bid,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        var (dialog, _) = CreatePersistentAuctionDialog(view, bid, actions, onSelected, scheme, minTop, closeOnBid: true);
        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

    public static (Dialog Dialog, Action<GameView, GameAction.PlaceBid, IReadOnlyList<GameAction>, Action<GameAction>> Update) CreatePersistentAuctionDialog(
        GameView view,
        GameAction.PlaceBid initialBid,
        IReadOnlyList<GameAction> initialActions,
        Action<GameAction> initialOnSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        bool closeOnBid = false,
        bool defaultToWithdraw = false)
    {
        var initialTile = view.Tiles[initialBid.Position];
        var dialog = new Dialog
        {
            Title = $" Auction — {initialTile.Name} ",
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
        };
        dialog.Add(content);

        Action<GameAction> currentOnSelected = initialOnSelected;
        IReadOnlyList<GameAction> currentActions = initialActions;
        GameAction.PlaceBid currentBid = initialBid;

        var waitingForRound = false;
        var passBtn = new Button { Text = "Pass" };
        var bidBtn = new Button { Text = $"Bid {BoardView.ActiveCurrencySymbol}{initialBid.Amount}", IsDefault = true };

        passBtn.Accepting += (_, e) =>
        {
            var passAction = currentActions.FirstOrDefault(a => a is GameAction.PassAuction) ?? currentActions[^1];
            currentOnSelected(passAction);
            dialog.RequestStop();
            e.Handled = true;
        };

        bidBtn.Accepting += (_, e) =>
        {
            if (waitingForRound)
            {
                e.Handled = true;
                return;
            }
            var cb = currentOnSelected;
            var chosen = currentBid;
            if (closeOnBid)
                dialog.RequestStop();
            else
            {
                waitingForRound = true;
                bidBtn.Text = "Waiting…";
                dialog.SetNeedsDraw();
            }
            cb(chosen);
            e.Handled = true;
        };

        // Terminal.Gui 2.6 gives default arrows (► ◄) to the last button added
        if (defaultToWithdraw)
        {
            dialog.AddButton(bidBtn);
            dialog.AddButton(passBtn);
        }
        else
        {
            dialog.AddButton(passBtn);
            dialog.AddButton(bidBtn);
        }

        void Render(GameView v, GameAction.PlaceBid bid, IReadOnlyList<GameAction> actions, Action<GameAction> onSelected)
        {
            currentBid = bid;
            currentActions = actions;
            currentOnSelected = onSelected;

            content.RemoveAll();
            var tile = v.Tiles[bid.Position];
            var me = v.Players.FirstOrDefault(p => p.Id == v.CurrentPlayerId);
            var highBidder = bid.HighBidderId is { } hid
                ? v.Players.FirstOrDefault(p => p.Id == hid)?.Name ?? "Unknown"
                : null;

            dialog.Title = $" Auction — {tile.Name} ";
            var rowY = 1;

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
                content.Add(lbl);
            }

            AddSeg($"Face value: {BoardView.ActiveCurrencySymbol}{tile.Price}", normalAttr.Foreground);
            rowY++;

            if (bid.HighBid > 0)
            {
                var bidderSuffix = highBidder is not null ? $" ({highBidder})" : "";
                var bidderName = highBidder ?? "";
                var entry = $"{bidderName}\0{bid.HighBid}";
                if (recentBids.Count == 0 || recentBids[^1] != entry)
                {
                    recentBids.Add(entry);
                    if (recentBids.Count > 4)
                        recentBids.RemoveAt(0);
                }
                AddSeg($"Current bid: {BoardView.ActiveCurrencySymbol}{bid.HighBid}{bidderSuffix}", Terminal.Gui.Drawing.Color.BrightYellow);
                if (recentBids.Count > 1)
                {
                    var parts = new List<string>();
                    string? prevBidder = null;
                    foreach (var raw in recentBids.AsEnumerable().Reverse())
                    {
                        var sep = raw.IndexOf('\0');
                        var b = sep >= 0 ? raw[..sep] : "";
                        var amt = sep >= 0 ? raw[(sep + 1)..] : raw;
                        if (b == prevBidder && parts.Count > 0)
                            parts[^1] += $", {BoardView.ActiveCurrencySymbol}{amt}";
                        else
                            parts.Add(string.IsNullOrEmpty(b) ? $"{BoardView.ActiveCurrencySymbol}{amt}" : $"{b} {BoardView.ActiveCurrencySymbol}{amt}");
                        prevBidder = b;
                    }
                    rowY++;
                    AddSeg($"Recent: {string.Join(" · ", parts)}", Terminal.Gui.Drawing.Color.Gray);
                }
            }
            else
            {
                AddSeg("Current bid: (no bids yet)", Terminal.Gui.Drawing.Color.Gray);
            }
            rowY++;

            if (me is not null)
            {
                AddSeg($"Your cash: {BoardView.ActiveCurrencySymbol}{me.Cash} (after bid: {BoardView.ActiveCurrencySymbol}{me.Cash - bid.Amount})", Terminal.Gui.Drawing.Color.Gray);
                rowY++;
            }

            rowY++;
            var diff = bid.Amount - tile.Price;
            var pct = tile.Price > 0 ? (int)Math.Round(diff * 100.0 / tile.Price) : 0;
            var bidPrefix = $"Suggested bid: {BoardView.ActiveCurrencySymbol}{bid.Amount} ";
            var deltaText = diff == 0
                ? $"({BoardView.ActiveCurrencySymbol}0 / 0% vs face)"
                : diff < 0
                    ? $"(-{BoardView.ActiveCurrencySymbol}{Math.Abs(diff)} / {pct}% vs face)"
                    : $"(+{BoardView.ActiveCurrencySymbol}{diff} / +{pct}% vs face)";
            var deltaColor = diff < 0
                ? Terminal.Gui.Drawing.Color.BrightGreen
                : diff > 0
                    ? Terminal.Gui.Drawing.Color.BrightRed
                    : Terminal.Gui.Drawing.Color.Gray;
            AddSeg(bidPrefix, normalAttr.Foreground, bg, 1);
            AddSeg(deltaText, deltaColor, bg, 1 + bidPrefix.Length);
            rowY++;

            if (me is not null)
            {
                foreach (var group in v.GetNewlyCompletedMonopolies(me, [bid.Position]))
                {
                    var (gBg, gFg) = BoardView.GetGroupColors(group);
                    var p = "★ Winning completes your ";
                    var pill = $" {group} ";
                    AddSeg(p, Terminal.Gui.Drawing.Color.BrightGreen, bg, 1);
                    AddSeg(pill, gFg, gBg, 1 + p.Length);
                    AddSeg(" monopoly!", Terminal.Gui.Drawing.Color.BrightGreen, bg, 1 + p.Length + pill.Length);
                    rowY++;
                }
            }
            if (bid.HighBidderId is { } hbId && hbId != v.CurrentPlayerId)
            {
                var bidderPlayer = v.Players.FirstOrDefault(p => p.Id == hbId);
                if (bidderPlayer is not null)
                {
                    foreach (var group in v.GetNewlyCompletedMonopolies(bidderPlayer, [bid.Position]))
                    {
                        var (gBg, gFg) = BoardView.GetGroupColors(group);
                        var p = $"⚠ Gives {bidderPlayer.Name} the ";
                        var pill = $" {group} ";
                        AddSeg(p, Terminal.Gui.Drawing.Color.BrightYellow, bg, 1);
                        AddSeg(pill, gFg, gBg, 1 + p.Length);
                        AddSeg(" monopoly!", Terminal.Gui.Drawing.Color.BrightYellow, bg, 1 + p.Length + pill.Length);
                        rowY++;
                    }
                }
            }

            waitingForRound = false;
            if (bid.Amount == 0)
            {
                AddSeg("⚠ Out of funds — you can only pass.", Terminal.Gui.Drawing.Color.BrightRed);
                rowY++;
                bidBtn.Text = "Out of funds";
                bidBtn.Enabled = false;
                bidBtn.IsDefault = false;
                passBtn.IsDefault = true;
                passBtn.SetFocus();
                return;
            }

            bidBtn.Enabled = true;
            bidBtn.Text = $"Bid {BoardView.ActiveCurrencySymbol}{bid.Amount}";
            bidBtn.SetFocus();
            content.SetNeedsLayout();
            content.SetNeedsDraw();
            dialog.SetNeedsLayout();
            dialog.SetNeedsDraw();
        }

        var hasPlacedBid = false;

        Render(view, initialBid, initialActions, initialOnSelected);
        if (defaultToWithdraw)
        {
            bidBtn.IsDefault = false;
            passBtn.IsDefault = true;
            passBtn.SetFocus();
        }
        return (dialog, (v, bid, actions, onSelected) =>
        {
            hasPlacedBid = true;
            Render(v, bid, actions, onSelected);
            if (hasPlacedBid)
            {
                passBtn.IsDefault = false;
                bidBtn.IsDefault = true;
                bidBtn.SetFocus();
            }
        });
    }

}
