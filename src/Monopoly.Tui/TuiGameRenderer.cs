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

        uiApp.Invoke(() => app.UpdateState(view, eventLine, dice));

        if (_delay > TimeSpan.Zero)
        {
            await Task.Delay(_delay, ct);
        }
    }

    public static (string? Line, (int D1, int D2, bool IsDouble, string Roller)? Dice) FormatEvent(GameEvent e, GameView view, int goSalary = 200, bool doubleGoOnLanding = false)
    {
        string Name(AccountId id) => view.Players.FirstOrDefault(p => p.Id == id)?.Name ?? id.Value.ToString();
        string Tile(int pos) => view.Tiles[pos].Name;

        return e switch
        {
            GameEvent.DiceRolled d => (
                $"{Name(d.AccountId)} rolled {d.Die1}+{d.Die2}{(d.IsDouble ? " (double)" : "")}",
                (d.Die1, d.Die2, d.IsDouble, Name(d.AccountId))),
            GameEvent.PlayerMoved m => (
                $"{Name(m.AccountId)} -> {Tile(m.ToPosition)}{(m.PassedGo ? (m.ToPosition == 0 ? $" (+£{(doubleGoOnLanding ? goSalary * 2 : goSalary)})" : $" (+£{goSalary} passed GO)") : "")}",
                null),
            GameEvent.PropertyPurchased p => (
                $"{Name(p.AccountId)} bought {p.TileName} (£{p.Price})",
                null),
            GameEvent.RentPaid r => (
                $"{Name(r.FromPlayerId)} paid £{r.Amount} rent to {Name(r.ToPlayerId)} ({r.TileName})",
                null),
            GameEvent.TaxPaid t => (
                $"{Name(t.AccountId)} paid £{t.Amount} tax ({t.TileName})",
                null),
            GameEvent.HouseBuilt b => (
                $"{Name(b.AccountId)} built on {b.TileName} (lvl {b.NewHouseCount}, -£{b.Cost})",
                null),
            GameEvent.CardDrawn c => (
                $"{Name(c.AccountId)} {c.Deck}: {c.Text}",
                null),
            GameEvent.SentToJail j => (
                $"{Name(j.AccountId)} sent to Jail",
                null),
            GameEvent.TradeAccepted tr => (
                $"{Name(tr.FromPlayerId)} traded with {Name(tr.ToPlayerId)}",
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
}
