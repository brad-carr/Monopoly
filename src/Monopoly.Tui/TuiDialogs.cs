using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public enum DialogKind
{
    Auction,
    ProposeTrade,
    IncomingTrade,
    BuyProperty,
    RaiseFunds,
    InJail,
    IncomeTax,
    ActionPicker,
    BuildHouses,
    Mortgage,
    Unmortgage,
    NewGame,
    MainMenu,
    Lobby,
    Other,
}

public static partial class TuiDialogs
{
    public static Dictionary<DialogKind, (int X, int Y)> DialogPositions { get; } = [];
    public static Action<DialogKind, int, int>? OnDialogMoved { get; set; }

    public static void ApplySavedPosition(Dialog dialog, DialogKind dialogKind)
    {
        if (DialogPositions.TryGetValue(dialogKind, out var pos))
        {
            var x = Math.Max(0, pos.X);
            var y = Math.Max(0, pos.Y);
            if (dialog.App?.Screen is { Width: > 0, Height: > 0 } screen)
            {
                var w = Math.Max(1, dialog.Frame.Width);
                var h = Math.Max(1, dialog.Frame.Height);
                x = Math.Clamp(x, 0, Math.Max(0, screen.Width - w));
                y = Math.Clamp(y, 0, Math.Max(0, screen.Height - h));
            }
            dialog.X = x;
            dialog.Y = y;
        }

        var lastX = -1;
        var lastY = -1;
        dialog.FrameChanged += (_, _) =>
        {
            var newX = Math.Max(0, dialog.Frame.X);
            var newY = Math.Max(0, dialog.Frame.Y);
            if (newX == lastX && newY == lastY) return;
            lastX = newX;
            lastY = newY;
            DialogPositions[dialogKind] = (newX, newY);
            OnDialogMoved?.Invoke(dialogKind, newX, newY);
        };
    }

    public static DialogKind GetDialogKind(IReadOnlyList<GameAction> actions) => actions switch
    {
        _ when actions.Any(a => a is GameAction.AcceptTrade) => DialogKind.IncomingTrade,
        _ when actions.Any(a => a is GameAction.ProposeTrade) => DialogKind.ProposeTrade,
        _ when actions.Any(a => a is GameAction.PlaceBid) => DialogKind.Auction,
        _ when actions.Any(a => a is GameAction.DeclareBankruptcy { Shortfall: > 0 }) => DialogKind.RaiseFunds,
        _ when actions.Any(a => a is GameAction.BuyProperty) => DialogKind.BuyProperty,
        _ when actions.Any(a => a is GameAction.RollForJailDouble or GameAction.PayJailFine or GameAction.UseGetOutOfJailFreeCard) => DialogKind.InJail,
        _ when actions.Any(a => a is GameAction.PayIncomeTaxFlat or GameAction.PayIncomeTaxPercent) => DialogKind.IncomeTax,
        _ => DialogKind.Other,
    };

    public static string DescribeAction(GameAction action, GameView view)
    {
        string TileName(int pos) => view.Tiles[pos].Name;
        var me = (BoardView.LocalPlayerId.HasValue
                ? view.Players.FirstOrDefault(p => p.Id == BoardView.LocalPlayerId.Value)
                : null)
            ?? view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);

        return action switch
        {
            GameAction.BuyProperty b =>
                $"Buy {TileName(b.Position)} ({BoardView.ActiveCurrencySymbol}{view.Tiles[b.Position].Price}" +
                (me is not null ? $", new balance: {BoardView.ActiveCurrencySymbol}{me.Cash - view.Tiles[b.Position].Price})" : ")"),
            GameAction.DeclineProperty d =>
                $"Decline {TileName(d.Position)} (send to auction)",
            GameAction.PayJailFine =>
                $"Pay {BoardView.ActiveCurrencySymbol}50 fine to leave Jail",
            GameAction.UseGetOutOfJailFreeCard =>
                "Use Get Out of Jail Free card",
            GameAction.RollForJailDouble =>
                "Roll for doubles",
            GameAction.PayIncomeTaxFlat f =>
                $"Pay flat {BoardView.ActiveCurrencySymbol}{f.Amount}",
            GameAction.PayIncomeTaxPercent pct =>
                $"Pay 10% ({BoardView.ActiveCurrencySymbol}{pct.Amount})",
            GameAction.BuildHouse bh =>
                $"Build on {TileName(bh.Position)} (-{BoardView.ActiveCurrencySymbol}{view.Tiles[bh.Position].HouseCost})",
            GameAction.SellHouse sh =>
                $"Sell house on {TileName(sh.Position)} (+{BoardView.ActiveCurrencySymbol}{view.GetHouseSellProceeds(sh.Position)})",
            GameAction.MortgageProperty mp =>
                $"Mortgage {TileName(mp.Position)} (+{BoardView.ActiveCurrencySymbol}{view.Tiles[mp.Position].MortgageValue})",
            GameAction.UnmortgageProperty up =>
                $"Unmortgage {TileName(up.Position)} (-{BoardView.ActiveCurrencySymbol}{view.GetUnmortgageCost(up.Position)})",
            GameAction.PlaceBid bid =>
                $"Bid {BoardView.ActiveCurrencySymbol}{bid.Amount} on {TileName(bid.Position)}",
            GameAction.PassAuction =>
                "Pass auction",
            GameAction.AcceptTrade =>
                "Accept trade",
            GameAction.RejectTrade =>
                "Reject trade",
            GameAction.EndTurnManagement =>
                "End turn",
            GameAction.DeclareBankruptcy =>
                "Declare bankruptcy",
            _ => action.GetType().Name,
        };
    }

    public static (Dialog Dialog, ListView List) CreateActionDialog(
        string title,
        string prompt,
        GameView view,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyDictionary<int, Terminal.Gui.Drawing.Color>>? onHighlightChanged = null,
        Action<IReadOnlyList<GameAction>>? onBatchSelected = null)
    {
        if (actions.OfType<GameAction.AcceptTrade>().FirstOrDefault() is { } accept)
            return CreateIncomingTradeDialog(view, accept, actions, onSelected, scheme, minTop);

        if (actions.OfType<GameAction.ProposeTrade>().FirstOrDefault() is { } propose)
            return CreateProposeTradeDialog(view, propose, actions, onSelected, scheme, minTop, onHighlightChanged);

        if (actions.OfType<GameAction.PlaceBid>().FirstOrDefault() is { } bid)
            return CreateAuctionDialog(view, bid, actions, onSelected, scheme, minTop);

        if (actions.Any(a => a is GameAction.DeclareBankruptcy { Shortfall: > 0 }) &&
            actions.Any(a => a is GameAction.SellHouse or GameAction.MortgageProperty))
            return CreateRaiseFundsDialog(view, actions, onSelected, scheme, minTop, onHighlightChanged, onBatchSelected);

        if (actions.OfType<GameAction.BuyProperty>().FirstOrDefault() is { } buy)
            return CreateBuyPropertyDialog(view, buy, actions, onSelected, scheme, minTop);

        if (actions.Any(a => a is GameAction.RollForJailDouble or GameAction.PayJailFine or GameAction.UseGetOutOfJailFreeCard))
            return CreateInJailDialog(view, actions, onSelected, scheme, minTop);

        if (actions.Any(a => a is GameAction.PayIncomeTaxFlat or GameAction.PayIncomeTaxPercent))
            return CreateIncomeTaxDialog(view, actions, onSelected, scheme, minTop);

        if (actions.Any(a => a is GameAction.EndTurnManagement))
            return CreateTurnDialog(view, actions, onSelected, scheme, minTop, onHighlightChanged);

        var labels = actions.Select(a => DescribeAction(a, view)).ToList();

        var dialog = new Dialog
        {
            Title = title,
            Width = 64,
            Height = Math.Min(20, Math.Max(10, labels.Count + 8)),
        };

        var label = new Label
        {
            X = 1,
            Y = 0,
            Width = Dim.Fill(1),
            Height = 1,
            Text = prompt,
        };

        var list = new ListView
        {
            X = 1,
            Y = 2,
            Width = Dim.Fill(1),
            Height = labels.Count,
            Source = new ListWrapper<string>(new System.Collections.ObjectModel.ObservableCollection<string>(labels)),
        };

        var okBtn = new Button
        {
            Text = "Confirm",
            IsDefault = true,
        };
        okBtn.Accepting += (_, e) =>
        {
            var idx = list.SelectedItem ?? 0;
            if (idx >= 0 && idx < actions.Count)
            {
                onSelected(actions[idx]);
                dialog.RequestStop();
            }
            e.Handled = true;
        };

        dialog.Add(label, list);
        dialog.AddButton(okBtn);
        return (dialog, list);
    }

    public static (string Title, string Prompt) GetPromptForActions(
        GameView view,
        IReadOnlyList<GameAction> actions)
    {
        if (actions.Any(a => a is GameAction.BuyProperty))
        {
            var buy = actions.OfType<GameAction.BuyProperty>().First();
            var tile = view.Tiles[buy.Position];
            return ("Buy Property", $"{tile.Name} — Face value: {BoardView.ActiveCurrencySymbol}{tile.Price}");
        }

        if (actions.Any(a => a is GameAction.RollForJailDouble or GameAction.PayJailFine))
            return ("In Jail", "Choose how to proceed this turn:");

        if (actions.Any(a => a is GameAction.PayIncomeTaxFlat or GameAction.PayIncomeTaxPercent))
            return ("Income Tax", "Choose how to pay Income Tax:");

        if (actions.Any(a => a is GameAction.PlaceBid or GameAction.PassAuction))
        {
            var bid = actions.OfType<GameAction.PlaceBid>().FirstOrDefault();
            var tile = bid is not null ? view.Tiles[bid.Position] : null;
            var high = bid is not null && bid.HighBid > 0 ? $" (Current bid: {BoardView.ActiveCurrencySymbol}{bid.HighBid})" : "";
            return ("Auction", tile is not null ? $"{tile.Name} — Face {BoardView.ActiveCurrencySymbol}{tile.Price}{high}" : "Place your bid:");
        }

        if (actions.Any(a => a is GameAction.AcceptTrade or GameAction.RejectTrade))
            return ("Trade Proposal from", "Review the trade offer:");

        if (actions.Any(a => a is GameAction.ProposeTrade))
            return ("Propose Trade", "Build your trade offer:");

        if (actions.Any(a => a is GameAction.DeclareBankruptcy { Shortfall: > 0 }) &&
            actions.Any(a => a is GameAction.SellHouse or GameAction.MortgageProperty))
            return ("Raise Funds", "Select assets to liquidate:");

        return ("Your Turn", "Choose an action:");
    }

}
