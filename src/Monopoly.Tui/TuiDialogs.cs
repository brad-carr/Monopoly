using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static class TuiDialogs
{
    public static string DescribeAction(GameAction action, GameView view)
    {
        string TileName(int pos) => view.Tiles[pos].Name;
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);

        return action switch
        {
            GameAction.BuyProperty b =>
                $"Buy {TileName(b.Position)} (£{view.Tiles[b.Position].Price}" +
                (me is not null ? $", new balance: £{me.Cash - view.Tiles[b.Position].Price})" : ")"),
            GameAction.DeclineProperty d =>
                $"Decline {TileName(d.Position)} (send to auction)",
            GameAction.PayJailFine =>
                "Pay £50 fine to leave Jail",
            GameAction.UseGetOutOfJailFreeCard =>
                "Use Get Out of Jail Free card",
            GameAction.RollForJailDouble =>
                "Roll for doubles",
            GameAction.PayIncomeTaxFlat f =>
                $"Pay flat £{f.Amount}",
            GameAction.PayIncomeTaxPercent pct =>
                $"Pay 10% (£{pct.Amount})",
            GameAction.BuildHouse bh =>
                $"Build on {TileName(bh.Position)} (-£{view.Tiles[bh.Position].HouseCost})",
            GameAction.SellHouse sh =>
                $"Sell house on {TileName(sh.Position)} (+£{view.GetHouseSellProceeds(sh.Position)})",
            GameAction.MortgageProperty mp =>
                $"Mortgage {TileName(mp.Position)} (+£{view.Tiles[mp.Position].MortgageValue})",
            GameAction.UnmortgageProperty up =>
                $"Unmortgage {TileName(up.Position)} (-£{view.GetUnmortgageCost(up.Position)})",
            GameAction.PlaceBid bid =>
                $"Bid £{bid.Amount} on {TileName(bid.Position)}",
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
        Action<GameAction> onSelected)
    {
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
            return ("Buy Property", $"{tile.Name} — Face value: £{tile.Price}");
        }

        if (actions.Any(a => a is GameAction.RollForJailDouble or GameAction.PayJailFine))
            return ("In Jail", "Choose how to proceed this turn:");

        if (actions.Any(a => a is GameAction.PayIncomeTaxFlat or GameAction.PayIncomeTaxPercent))
            return ("Income Tax", "Choose how to pay Income Tax:");

        if (actions.Any(a => a is GameAction.PlaceBid or GameAction.PassAuction))
        {
            var bid = actions.OfType<GameAction.PlaceBid>().FirstOrDefault();
            var tile = bid is not null ? view.Tiles[bid.Position] : null;
            var high = bid is not null && bid.HighBid > 0 ? $" (Current bid: £{bid.HighBid})" : "";
            return ("Auction", tile is not null ? $"{tile.Name} — Face £{tile.Price}{high}" : "Place your bid:");
        }

        if (actions.Any(a => a is GameAction.AcceptTrade or GameAction.RejectTrade))
            return ("Incoming Trade", "Review the trade offer:");

        return ("Your Turn", "Choose an action:");
    }
}
