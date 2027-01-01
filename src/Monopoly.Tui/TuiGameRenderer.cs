using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.App;

namespace Monopoly.Tui;

public sealed class TuiGameRenderer(
    IApplication uiApp,
    MonopolyTuiApp app,
    TimeSpan? eventDelay = null,
    Action<GameEvent.TradeRejected, GameView>? onTradeRejected = null,
    int goSalary = 200,
    bool doubleGoOnLanding = false) : IGameRenderer
{
    private readonly TimeSpan _delay = eventDelay ?? TimeSpan.FromMilliseconds(120);

    public async Task OnEventAsync(GameEvent gameEvent, GameView view, CancellationToken ct = default)
    {
        var (eventLine, dice) = FormatEvent(gameEvent, view, goSalary, doubleGoOnLanding);

        if (gameEvent is GameEvent.TradeRejected rejected)
            onTradeRejected?.Invoke(rejected, view);

        if (_delay > TimeSpan.Zero && gameEvent is GameEvent.DiceRolled dr)
        {
            var roller = view.Players.FirstOrDefault(p => p.Id == dr.AccountId)?.Name ?? dr.AccountId.Value.ToString();
            await AnimateDiceRollAsync(uiApp, app, view, dr.Die1, dr.Die2, roller, ct);
        }

        uiApp.Invoke(() => app.UpdateState(view, eventLine, dice));

        if (_delay > TimeSpan.Zero && gameEvent is not GameEvent.BidPlaced)
        {
            await Task.Delay(_delay, ct);
        }
    }

    public static async Task AnimateDiceRollAsync(
        Terminal.Gui.App.IApplication uiApp,
        MonopolyTuiApp app,
        GameView view,
        int targetD1,
        int targetD2,
        string roller,
        CancellationToken ct = default)
    {
        var axis1 = Random.Shared.Next(2) == 0 ? BoardView.DiceSpinAxis.Vertical : BoardView.DiceSpinAxis.Horizontal;
        var axis2 = Random.Shared.Next(2) == 0 ? BoardView.DiceSpinAxis.Vertical : BoardView.DiceSpinAxis.Horizontal;
        var rev1 = Random.Shared.Next(2) == 0;
        var rev2 = Random.Shared.Next(2) == 0;
        var total1 = Random.Shared.Next(8, 14);
        var total2 = Random.Shared.Next(10, 16);
        var frames = Math.Max(total1, total2);
        var maxSplit1 = axis1 == BoardView.DiceSpinAxis.Vertical ? 7 : 10;
        var maxSplit2 = axis2 == BoardView.DiceSpinAxis.Vertical ? 7 : 10;
        var from1 = Random.Shared.Next(1, 7);
        var from2 = Random.Shared.Next(1, 7);

        for (var i = 0; i <= frames; i++)
        {
            var s1 = i >= total1 ? maxSplit1 : Math.Clamp((int)Math.Round((double)i / total1 * maxSplit1), 0, maxSplit1);
            var s2 = i >= total2 ? maxSplit2 : Math.Clamp((int)Math.Round((double)i / total2 * maxSplit2), 0, maxSplit2);
            var f1 = new BoardView.DieSpinFrame(from1, targetD1, s1, axis1, rev1);
            var f2 = new BoardView.DieSpinFrame(from2, targetD2, s2, axis2, rev2);
            uiApp.Invoke(() =>
            {
                app.SetDiceSpinState((f1, f2));
                app.UpdateState(view, null, (targetD1, targetD2, targetD1 == targetD2, roller));
            });
            await Task.Delay(55, ct);
        }
        uiApp.Invoke(() => app.SetDiceSpinState(null));
    }

    public static (string? Line, (int D1, int D2, bool IsDouble, string Roller)? Dice) FormatEvent(GameEvent e, GameView view, int goSalary = 200, bool doubleGoOnLanding = false)
    {
        string Name(AccountId id) => view.Players.FirstOrDefault(p => p.Id == id)?.Name ?? id.Value.ToString();
        string Tile(int pos) => view.Tiles[pos].Name;

        return e switch
        {
            GameEvent.DiceRolled d => (
                $"{Name(d.AccountId)} rolled {d.Die1}+{d.Die2}{(view.Players.FirstOrDefault(p => p.Id == d.AccountId)?.InJail == true ? (d.IsDouble ? " (double, jailbreak!)" : " (still in Jail)") : (d.IsDouble ? " (double)" : ""))}",
                (d.Die1, d.Die2, d.IsDouble, Name(d.AccountId))),
            GameEvent.PlayerMoved m => (
                $"{Name(m.AccountId)} -> {Tile(m.ToPosition)}{(m.PassedGo ? (m.ToPosition == 0 ? $" (+{BoardView.ActiveCurrencySymbol}{(doubleGoOnLanding ? goSalary * 2 : goSalary)})" : $" (+{BoardView.ActiveCurrencySymbol}{goSalary} passed GO)") : "")}",
                null),
            GameEvent.PropertyPurchased p => (
                $"{Name(p.AccountId)} bought {p.TileName} ({BoardView.ActiveCurrencySymbol}{p.Price})",
                null),
            GameEvent.AuctionStarted a => (
                $"Auction started for {a.TileName}",
                null),
            GameEvent.AuctionWon w => (
                $"{Name(w.WinnerId)} won {w.TileName} at auction ({BoardView.ActiveCurrencySymbol}{w.Amount})",
                null),
            GameEvent.AuctionNoSale ns => (
                $"Auction for {ns.TileName} ended — all withdrew",
                null),
            GameEvent.RentPaid r => (
                $"{Name(r.FromPlayerId)} paid {BoardView.ActiveCurrencySymbol}{r.Amount} rent to {Name(r.ToPlayerId)} ({r.TileName})",
                null),
            GameEvent.TaxPaid t => (
                $"{Name(t.AccountId)} paid {BoardView.ActiveCurrencySymbol}{t.Amount} tax ({t.TileName})",
                null),
            GameEvent.HouseBuilt b => (
                $"{Name(b.AccountId)} built on {b.TileName} (lvl {b.NewHouseCount}, -{BoardView.ActiveCurrencySymbol}{b.Cost})",
                null),
            GameEvent.CardDrawn c => (
                $"{Name(c.AccountId)} {c.Deck}: {(doubleGoOnLanding && c.Text.Contains("Advance to Go", StringComparison.OrdinalIgnoreCase) ? c.Text.Replace($"{BoardView.ActiveCurrencySymbol}{goSalary}", $"{BoardView.ActiveCurrencySymbol}{goSalary * 2}") : c.Text)}",
                null),
            GameEvent.SentToJail j => (
                $"{Name(j.AccountId)} sent to Jail",
                null),
            GameEvent.TradeAccepted tr => (
                FormatTradeAccepted(Name(tr.FromPlayerId), Name(tr.ToPlayerId), tr, view),
                null),
            GameEvent.PlayerBankrupt bk => (
                $"{Name(bk.AccountId)} went BANKRUPT!",
                null),
            GameEvent.GameEnded end => (
                $"GAME OVER! Winner: {Name(end.WinnerId)} after {end.TotalTurns} turns.",
                null),
            _ => (null, null),
        };
    }

    private static string FormatTradeAccepted(string fromName, string toName, GameEvent.TradeAccepted tr, GameView view)
    {
        static string Summarize(int cash, IReadOnlyList<int>? positions, GameView v)
        {
            var items = new List<string>();
            if (positions is not null)
                items.AddRange(positions.Select(p => v.Tiles[p].Name));
            if (cash > 0)
                items.Add($"{BoardView.ActiveCurrencySymbol}{cash}");
            return items.Count > 0 ? string.Join(", ", items) : "nothing";
        }

        var gave = Summarize(tr.OfferedCash, tr.OfferedPositions, view);
        var got = Summarize(tr.RequestedCash, tr.RequestedPositions, view);
        return $"{fromName} traded with {toName}: {gave} ↔ {got}";
    }
}
