using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.App;

namespace Monopoly.Tui;

public sealed class HumanTuiPersona(IApplication uiApp, string name, string token = "🎩", MonopolyTuiApp? hostApp = null) : IPlayerPersona
{
    public string Name { get; } = name;
    public string Token { get; } = token;

    private Terminal.Gui.Views.Dialog? _activeAuctionDialog;
    private Terminal.Gui.Views.Dialog? _activeTradeDialog;
    private int _activeAuctionPos = -1;
    private int _lastDeclinedPos = -1;
    private Action<GameView, GameAction.PlaceBid, IReadOnlyList<GameAction>, Action<GameAction>>? _activeAuctionUpdate;
    private GameAction.ProposeTrade? _pendingRejectedTrade;
    private string? _pendingRejectedBy;
    private readonly Queue<GameAction> _pendingActions = new();

    public bool KeepTradeOpenOnSubmit { get; set; }
    public Action<string?>? OnActivity { get; set; }

    public void CloseActiveTrade()
    {
        if (_activeTradeDialog is { } d)
        {
            _activeTradeDialog = null;
            uiApp.Invoke(() => d.RequestStop());
        }
    }

    public void NotifyTradeRejected(GameAction.ProposeTrade trade, string rejectedByName)
    {
        _pendingRejectedTrade = trade;
        _pendingRejectedBy = rejectedByName;
    }

    public void CloseActiveAuction()
    {
        if (_activeAuctionDialog is { } d)
        {
            _activeAuctionDialog = null;
            _activeAuctionPos = -1;
            _activeAuctionUpdate = null;
            d.RequestStop();
        }
    }

    public Task<GameAction> ChooseActionAsync(
        GameView view,
        IReadOnlyList<GameAction> validActions,
        CancellationToken ct = default)
    {
        if (ct.IsCancellationRequested)
            return Task.FromCanceled<GameAction>(ct);

        if (validActions.Count == 0)
            return Task.FromResult<GameAction>(new GameAction.EndTurnManagement());

        while (_pendingActions.Count > 0)
        {
            var next = _pendingActions.Dequeue();
            if (validActions.Contains(next))
                return Task.FromResult(next);
        }

        if (validActions.Count == 1)
        {
            if (!(validActions[0] is GameAction.PassAuction passOnly &&
                  _activeAuctionDialog is not null &&
                  _activeAuctionPos == passOnly.Position))
            {
                return Task.FromResult(validActions[0]);
            }
        }

        var tcs = new TaskCompletionSource<GameAction>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reg = ct.Register(() => tcs.TrySetCanceled(ct));
        _ = tcs.Task.ContinueWith(_ => reg.Dispose(), TaskScheduler.Default);

        uiApp.Invoke(() =>
        {
            if (validActions.Count == 1 &&
                validActions[0] is GameAction.PassAuction solePass &&
                _activeAuctionDialog is not null &&
                _activeAuctionPos == solePass.Position &&
                _activeAuctionUpdate is not null)
            {
                _activeAuctionUpdate(
                    view,
                    new GameAction.PlaceBid(solePass.Position, 0, HighBid: -1),
                    validActions,
                    action => tcs.TrySetResult(action));
                return;
            }

            if (validActions.OfType<GameAction.PlaceBid>().FirstOrDefault() is { } incomingBid)
            {
                if (_activeAuctionDialog is not null && _activeAuctionPos == incomingBid.Position && _activeAuctionUpdate is not null)
                {
                    _activeAuctionUpdate(view, incomingBid, validActions, action => tcs.TrySetResult(action));
                    return;
                }

                CloseActiveAuction();

                var defaultToWithdraw = _lastDeclinedPos == incomingBid.Position;
                _lastDeclinedPos = -1;

                var (auctionDialog, update) = TuiDialogs.CreatePersistentAuctionDialog(
                    view,
                    incomingBid,
                    validActions,
                    action => tcs.TrySetResult(action),
                    hostApp?.GetScheme(),
                    hostApp?.StatsTableBottomY ?? 0,
                    defaultToWithdraw: defaultToWithdraw);

                _activeAuctionDialog = auctionDialog;
                TuiDialogs.ApplySavedPosition(auctionDialog, DialogKind.Auction);
                auctionDialog.KeyDown += (_, _) => OnActivity?.Invoke(null);
                _activeAuctionPos = incomingBid.Position;
                _activeAuctionUpdate = update;

                hostApp?.SetDimmed(true, new Dictionary<int, Terminal.Gui.Drawing.Color>
                {
                    [incomingBid.Position] = Terminal.Gui.Drawing.Color.BrightCyan,
                });
                try
                {
                    uiApp.Run(auctionDialog);
                }
                finally
                {
                    _activeAuctionDialog = null;
                    _activeAuctionPos = -1;
                    _activeAuctionUpdate = null;
                    auctionDialog.Dispose();
                    hostApp?.SetDimmed(false, null);
                }

                if (!tcs.Task.IsCompleted)
                {
                    tcs.TrySetResult(validActions.FirstOrDefault(a => a is GameAction.PassAuction) ?? validActions[^1]);
                }
                return;
            }

            CloseActiveAuction();

            if (_pendingRejectedTrade is { } rejectedTrade && _pendingRejectedBy is { } rejectedBy)
            {
                _pendingRejectedTrade = null;
                _pendingRejectedBy = null;
                string[] quips =
                [
                    $"{rejectedBy} rejected your offer.",
                    $"{rejectedBy} laughed and passed.",
                    $"{rejectedBy} wants a sweeter deal.",
                    $"{rejectedBy} shook their head — no deal.",
                    $"{rejectedBy} says: not a chance!",
                    $"{rejectedBy} folded their arms and declined.",
                ];
                var msg = quips[Random.Shared.Next(quips.Length)];
                GameAction? rejResult = null;
                var tradeActions = new List<GameAction> { rejectedTrade };
                tradeActions.AddRange(validActions);
                var (rejDlg, _) = TuiDialogs.CreateProposeTradeDialog(
                    view,
                    rejectedTrade,
                    tradeActions,
                    chosen => rejResult = chosen,
                    hostApp?.GetScheme(),
                    hostApp?.StatsTableBottomY ?? 0,
                    onHighlightChanged: map => hostApp?.SetDimmed(true, map),
                    rejectionMessage: msg,
                    keepOpenOnSubmit: KeepTradeOpenOnSubmit);

                _activeTradeDialog = rejDlg;
                TuiDialogs.ApplySavedPosition(rejDlg, DialogKind.ProposeTrade);
                rejDlg.KeyDown += (_, _) => OnActivity?.Invoke(null);
                hostApp?.SetDimmed(true);
                try
                {
                    uiApp.Run(rejDlg);
                }
                finally
                {
                    if (_activeTradeDialog == rejDlg)
                        _activeTradeDialog = null;
                    rejDlg.Dispose();
                    hostApp?.SetDimmed(false);
                }

                if (rejResult is GameAction.ProposeTrade revisedTrade)
                {
                    tcs.TrySetResult(revisedTrade);
                    return;
                }
                // Cancelled / Esc on rejected-trade dialog: fall through to turn bar instead of ending turn!
            }

            // Use docked Powerline bottom action bar for normal Your Turn management (no board dimming!)
            var isNormalTurn = hostApp is not null
                && validActions.Any(a => a is GameAction.EndTurnManagement)
                && !validActions.Any(a => a is GameAction.BuyProperty
                    or GameAction.PlaceBid
                    or GameAction.RollForJailDouble
                    or GameAction.PayJailFine
                    or GameAction.PayIncomeTaxFlat
                    or GameAction.PayIncomeTaxPercent
                    or GameAction.AcceptTrade
                    or GameAction.ProposeTrade
                    or GameAction.DeclareBankruptcy { Shortfall: > 0 });

            if (isNormalTurn)
            {
                void ShowTurn()
                {
                    hostApp!.ShowTurnBar(view, validActions, action =>
                    {
                        if (action is GameAction.ProposeTrade seed)
                        {
                            GameAction? tradeResult = null;
                            var tradeActions = new List<GameAction> { seed };
                            tradeActions.AddRange(validActions);
                            var (dlg, _) = TuiDialogs.CreateActionDialog(
                                "Propose Trade",
                                "",
                                view,
                                tradeActions,
                                chosen => tradeResult = chosen,
                                hostApp.GetScheme(),
                                hostApp.StatsTableBottomY,
                                onHighlightChanged: map => hostApp.SetDimmed(true, map));

                            TuiDialogs.ApplySavedPosition(dlg, DialogKind.ProposeTrade);
                            dlg.KeyDown += (_, _) => OnActivity?.Invoke(null);
                            hostApp.SetDimmed(true);
                            try
                            {
                                uiApp.Run(dlg);
                            }
                            finally
                            {
                                dlg.Dispose();
                                hostApp.SetDimmed(false, null);
                            }

                            if (tradeResult is GameAction.ProposeTrade finalTrade)
                                tcs.TrySetResult(finalTrade);
                            else
                                ShowTurn();
                            return;
                        }

                        tcs.TrySetResult(action);
                    },
                    onBatchSelected: batch =>
                    {
                        for (var i = 1; i < batch.Count; i++)
                            _pendingActions.Enqueue(batch[i]);
                        tcs.TrySetResult(batch[0]);
                    });
                }

                ShowTurn();
                return;
            }

            var (title, prompt) = TuiDialogs.GetPromptForActions(view, validActions);
            var (dialog, _) = TuiDialogs.CreateActionDialog(
                title,
                prompt,
                view,
                validActions,
                action =>
                {
                    if (action is GameAction.DeclineProperty dp)
                        _lastDeclinedPos = dp.Position;
                    tcs.TrySetResult(action);
                },
                hostApp?.GetScheme(),
                hostApp?.StatsTableBottomY ?? 0,
                onHighlightChanged: map => hostApp?.SetDimmed(true, map),
                onBatchSelected: batch =>
                {
                    for (var i = 1; i < batch.Count; i++)
                        _pendingActions.Enqueue(batch[i]);
                    tcs.TrySetResult(batch[0]);
                });
            var kind = validActions switch
            {
                _ when validActions.Any(a => a is GameAction.AcceptTrade) => DialogKind.IncomingTrade,
                _ when validActions.Any(a => a is GameAction.ProposeTrade) => DialogKind.ProposeTrade,
                _ when validActions.Any(a => a is GameAction.PlaceBid) => DialogKind.Auction,
                _ when validActions.Any(a => a is GameAction.DeclareBankruptcy { Shortfall: > 0 }) => DialogKind.RaiseFunds,
                _ when validActions.Any(a => a is GameAction.BuyProperty) => DialogKind.BuyProperty,
                _ when validActions.Any(a => a is GameAction.RollForJailDouble or GameAction.PayJailFine or GameAction.UseGetOutOfJailFreeCard) => DialogKind.InJail,
                _ when validActions.Any(a => a is GameAction.PayIncomeTaxFlat or GameAction.PayIncomeTaxPercent) => DialogKind.IncomeTax,
                _ => DialogKind.Other,
            };
            TuiDialogs.ApplySavedPosition(dialog, kind);
            dialog.KeyDown += (_, _) => OnActivity?.Invoke(null);

            Dictionary<int, Terminal.Gui.Drawing.Color>? highlighted = null;
            if (validActions.OfType<GameAction.AcceptTrade>().FirstOrDefault() is { } trade)
            {
                highlighted = [];
                if (trade.OfferedPositions is not null)
                    foreach (var p in trade.OfferedPositions)
                        highlighted[p] = Terminal.Gui.Drawing.Color.BrightGreen;
                if (trade.RequestedPositions is not null)
                    foreach (var p in trade.RequestedPositions)
                        highlighted[p] = Terminal.Gui.Drawing.Color.BrightRed;
            }
            else if (validActions.OfType<GameAction.PlaceBid>().FirstOrDefault() is { } bid)
            {
                highlighted = new Dictionary<int, Terminal.Gui.Drawing.Color>
                {
                    [bid.Position] = Terminal.Gui.Drawing.Color.BrightCyan,
                };
            }

            else if (validActions.OfType<GameAction.BuyProperty>().FirstOrDefault() is { } buyProp)
            {
                highlighted = new Dictionary<int, Terminal.Gui.Drawing.Color>
                {
                    [buyProp.Position] = Terminal.Gui.Drawing.Color.BrightCyan,
                };
            }

            else if (validActions.Any(a => a is GameAction.RollForJailDouble or GameAction.PayJailFine or GameAction.UseGetOutOfJailFreeCard))
            {
                highlighted = new Dictionary<int, Terminal.Gui.Drawing.Color>
                {
                    [10] = Terminal.Gui.Drawing.Color.BrightYellow,
                };
            }

            hostApp?.SetDimmed(true, highlighted);
            try
            {
                uiApp.Run(dialog);
            }
            finally
            {
                dialog.Dispose();
                hostApp?.SetDimmed(false, null);
            }

            if (!tcs.Task.IsCompleted)
            {
                tcs.TrySetResult(validActions[^1]);
            }
        });

        return tcs.Task;
    }
}
