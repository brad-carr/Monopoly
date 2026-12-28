using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;

namespace Monopoly.ConsoleApp;

public sealed class HumanConsolePersona(string name, string token) : IPlayerPersona
{
    private string? _activeSubmenu;
    private int? _lastSubmenuTop;
    private readonly Queue<GameAction> _pendingActions = [];
    private GameAction.ProposeTrade? _currentProposal;
    private bool _proposalPendingOutcome;
    private int _lastProposalMeCash;
    private int _lastProposalTop;
    private string? _lastIncomingKey;
    private readonly List<string> _rejectedIncomingRequests = [];
    private readonly List<string> _rejectedIncomingOffers = [];
    private int _lastIncomingRequestedCash;
    private int _lastIncomingOfferedCash;
    private int _lastIncomingLines;
    private int? _lastMenuTop;

    internal static int IncomingTradeClearLines(int optionCount) => 4 + 2 + optionCount + 1 + 1;

    internal static IReadOnlyList<string> FormatTradeFlow(
        string fromName,
        string toName,
        int offeredCash,
        int requestedCash,
        IReadOnlyList<string> offeredProps,
        IReadOnlyList<string> requestedProps,
        IReadOnlyList<int>? offeredPrices = null,
        IReadOnlyList<int>? requestedPrices = null)
    {
        var items = new List<(bool Outgoing, string Label)>();
        var netCash = offeredCash - requestedCash;
        if (netCash > 0)
            items.Add((true, $"£{netCash}"));
        else if (netCash < 0)
            items.Add((false, $"£{-netCash}"));

        var propNameWidth = offeredProps.Concat(requestedProps).Select(p => p.Length).DefaultIfEmpty(0).Max();
        var priceWidth = (offeredPrices ?? []).Concat(requestedPrices ?? []).Select(p => p.ToString().Length).DefaultIfEmpty(0).Max();

        for (var i = 0; i < offeredProps.Count; i++)
        {
            var label = offeredPrices is not null && i < offeredPrices.Count
                ? $"{offeredProps[i].PadRight(propNameWidth)}  (£{offeredPrices[i].ToString().PadLeft(priceWidth)})"
                : offeredProps[i];
            items.Add((true, label));
        }
        for (var i = 0; i < requestedProps.Count; i++)
        {
            var label = requestedPrices is not null && i < requestedPrices.Count
                ? $"{requestedProps[i].PadRight(propNameWidth)}  (£{requestedPrices[i].ToString().PadLeft(priceWidth)})"
                : requestedProps[i];
            items.Add((false, label));
        }

        if (items.Count == 0)
            return [];

        var maxLen = items.Max(x => x.Label.Length);
        var fromCol = fromName;
        var toCol = toName;
        var lines = new List<string>(items.Count + 2);
        foreach (var (outgoing, label) in items)
        {
            var padLeft = (maxLen - label.Length) / 2;
            var centered = label.PadLeft(label.Length + padLeft).PadRight(maxLen);
            var arrow = outgoing ? "──►" : "◄──";
            var color = outgoing ? Ansi.BrightRed : Ansi.BrightGreen;
            lines.Add($"  {fromCol}  {color}{arrow}  {centered}  {arrow}{Ansi.Reset}  {toCol}");
        }

        if (offeredPrices is not null || requestedPrices is not null)
        {
            var offeredTotal = offeredCash + (offeredPrices?.Sum() ?? 0);
            var requestedTotal = requestedCash + (requestedPrices?.Sum() ?? 0);
            var net = requestedTotal - offeredTotal;
            var netColor = net >= 0 ? Ansi.BrightGreen : Ansi.BrightRed;
            var netLabel = net >= 0 ? $"+£{net}" : $"-£{-net}";
            var pctPart = requestedTotal > 0 && net != 0
                ? $" / {(net >= 0 ? "+" : "-")}{Math.Abs((int)Math.Round(net * 100.0 / requestedTotal))}%"
                : "";
            lines.Add("");
            lines.Add($"  Total: £{offeredTotal} paid vs £{requestedTotal} received ({netColor}{netLabel}{pctPart}{Ansi.Reset} to you)");
        }

        return lines;
    }

    internal static bool IsTradeable(GameView view, int position)
    {
        var group = view.Tiles[position].ColorGroup;
        if (group == ColorGroup.None)
            return view.GetProperty(position).Houses == 0;
        return !view.Tiles.Where(t => t.ColorGroup == group).Any(t => view.GetProperty(t.Position).Houses > 0);
    }

    public string Name { get; } = name;
    public string Token { get; } = token;

    public Task<GameAction> ChooseActionAsync(
        GameView view,
        IReadOnlyList<GameAction> validActions,
        CancellationToken ct = default)
    {
        if (validActions.Count == 1)
        {
            _pendingActions.Clear();
            return Task.FromResult(validActions[0]);
        }

        // Drain queued survival-mode liquidation actions while still valid
        while (_pendingActions.Count > 0)
        {
            var next = _pendingActions.Dequeue();
            if (validActions.Contains(next))
            {
                return Task.FromResult(next);
            }
        }

        var me = view.GetPlayer(view.CurrentPlayerId);
        var endMgmt = validActions.OfType<GameAction.EndTurnManagement>().FirstOrDefault();
        if (endMgmt is not null)
        {
            _pendingActions.Clear();
            var chosen = ChooseManagementAction(me, view, validActions, endMgmt);
            if (chosen is GameAction.EndTurnManagement)
                _currentProposal = null;
            return Task.FromResult(chosen);
        }

        // Survival / debt liquidation mode: allow multi-selecting all sells/mortgages up front
        var bankrupt = validActions.OfType<GameAction.DeclareBankruptcy>().FirstOrDefault();
        var liquidateOptions = validActions
            .Where(a => a is GameAction.SellHouse or GameAction.MortgageProperty)
            .ToList();
        if (bankrupt is not null && liquidateOptions.Count > 0 && !Console.IsInputRedirected)
        {
            var picked = PickLiquidationActions(me, liquidateOptions, view, label: "Raise funds", shortfall: bankrupt.Shortfall);
            if (picked is { Count: > 0 })
            {
                foreach (var action in picked)
                    _pendingActions.Enqueue(action);
                return Task.FromResult(_pendingActions.Dequeue());
            }
        }

        var acceptTrade = validActions.OfType<GameAction.AcceptTrade>().FirstOrDefault();
        var isRevisedIncoming = false;
        if (acceptTrade is not null && acceptTrade.FromPlayerId is AccountId fromId)
        {
            var fromName = view.GetPlayer(fromId).Name;
            var offerKey = $"{fromId}:{string.Join(",", acceptTrade.OfferedPositions ?? [])}:{string.Join(",", acceptTrade.RequestedPositions ?? [])}";
            if (_lastIncomingKey == offerKey && (_lastIncomingRequestedCash > 0 || _lastIncomingOfferedCash > 0))
            {
                isRevisedIncoming = true;
                if (_lastIncomingRequestedCash > 0)
                    _rejectedIncomingRequests.Add($"£{_lastIncomingRequestedCash}");
                if (_lastIncomingOfferedCash > 0)
                    _rejectedIncomingOffers.Add($"£{_lastIncomingOfferedCash}");
                if (!Console.IsInputRedirected && _lastIncomingLines > 0)
                    Console.Write(Ansi.ClearLinesUp(_lastIncomingLines));
            }
            else
            {
                _lastIncomingKey = offerKey;
                _rejectedIncomingRequests.Clear();
                _rejectedIncomingOffers.Clear();
                _lastIncomingLines = 0;
            }
            _lastIncomingRequestedCash = acceptTrade.RequestedCash;
            _lastIncomingOfferedCash = acceptTrade.OfferedCash;

            var rejectedHistory = new List<string>();
            if (isRevisedIncoming && _rejectedIncomingOffers.Count > 0)
                rejectedHistory.Add($"their offer: {string.Join(", ", _rejectedIncomingOffers)}");
            if (isRevisedIncoming && _rejectedIncomingRequests.Count > 0)
                rejectedHistory.Add($"their request: {string.Join(", ", _rejectedIncomingRequests)}");

            var flowLines = FormatTradeFlow(
                me.Name,
                fromName,
                offeredCash: acceptTrade.RequestedCash,
                requestedCash: acceptTrade.OfferedCash,
                offeredProps: (acceptTrade.RequestedPositions ?? []).Select(p => view.Tiles[p].Name).ToList(),
                requestedProps: (acceptTrade.OfferedPositions ?? []).Select(p => view.Tiles[p].Name).ToList(),
                offeredPrices: (acceptTrade.RequestedPositions ?? []).Select(p => view.Tiles[p].Price).ToList(),
                requestedPrices: (acceptTrade.OfferedPositions ?? []).Select(p => view.Tiles[p].Price).ToList());

            Console.WriteLine($"\n{ConsoleWorkflow.FormatBreadcrumbs(["Incoming Trade", fromName])}\n");
            foreach (var line in flowLines)
                Console.WriteLine(line);
            var incomingNotes = GetMonopolyNotes(view, me, view.GetPlayer(fromId), acceptTrade.OfferedPositions ?? [], acceptTrade.RequestedPositions ?? []);
            foreach (var note in incomingNotes)
                Console.WriteLine($"  {note}");
            if (rejectedHistory.Count > 0)
                Console.WriteLine($"  (rejected: {string.Join("; ", rejectedHistory)})");
            // header(3) + flow + notes + rejected + blank(1) + options + blank(1) + Choose(1) + rejection feedback(1)
            _lastIncomingLines = 3 + flowLines.Count + incomingNotes.Count + (rejectedHistory.Count > 0 ? 1 : 0) + 1 + validActions.Count + 2 + 1;
        }
        else
        {
            _lastIncomingKey = null;
            _rejectedIncomingRequests.Clear();
            _rejectedIncomingOffers.Clear();
            _lastIncomingRequestedCash = 0;
            _lastIncomingOfferedCash = 0;
            _lastIncomingLines = 0;
        }

        var buyProp = validActions.OfType<GameAction.BuyProperty>().FirstOrDefault();
        if (buyProp is not null)
        {
            var tile = view.Tiles[buyProp.Position];
            var options = validActions.Select((a, i) => a switch
            {
                GameAction.BuyProperty => $"[{i + 1}] Buy (new balance: £{me.Cash - tile.Price})",
                GameAction.DeclineProperty => $"[{i + 1}] Decline (send to auction)",
                _ => $"[{i + 1}] {Describe(a, view)}"
            }).ToList();
            _lastMenuTop = ConsoleWorkflow.RenderMenu(["Turn", $"Buy {tile.Name} (£{tile.Price})"], options);
            var buyChoice = ReadChoice(1, validActions.Count);
            return Task.FromResult(validActions[buyChoice - 1]);
        }

        var passAuction = validActions.OfType<GameAction.PassAuction>().FirstOrDefault();
        if (passAuction is not null)
        {
            var tile = view.Tiles[passAuction.Position];
            var placeBid = validActions.OfType<GameAction.PlaceBid>().FirstOrDefault();
            var bestBidText = placeBid is { HighBid: > 0, HighBidderId: AccountId hbId }
                ? $"£{placeBid.HighBid} ({view.GetPlayer(hbId).Name})"
                : "none yet";
            if (_lastMenuTop is int prevTop)
                ConsoleWorkflow.ClearFrom(prevTop);
            var options = validActions.Select((a, i) => a switch
            {
                GameAction.PlaceBid b => FormatBidOption(i + 1, b.Amount, tile.Price, me.Cash),
                GameAction.PassAuction => $"[{i + 1}] Withdraw",
                _ => $"[{i + 1}] {Describe(a, view)}"
            }).ToList();
            _lastMenuTop = ConsoleWorkflow.RenderMenu(["Auction", $"{tile.Name} (£{tile.Price})"], options, subtitle: $"Best bid: {bestBidText}");
            var auctionChoice = ReadChoice(1, validActions.Count);
            return Task.FromResult(validActions[auctionChoice - 1]);
        }
        _lastMenuTop = null;

        if (acceptTrade is not null)
        {
            Console.WriteLine();
            for (var i = 0; i < validActions.Count; i++)
                Console.WriteLine($"  [{i + 1}] {Describe(validActions[i], view)}");
            var tradeChoice = ReadChoice(1, validActions.Count);
            return Task.FromResult(validActions[tradeChoice - 1]);
        }

        var turnOptions = validActions.Select((a, i) => $"[{i + 1}] {Describe(a, view)}").ToList();
        var breadcrumbs = validActions.OfType<GameAction.RollForJailDouble>().Any()
            ? new[] { "Turn", "In Jail" }
            : new[] { "Turn" };
        ConsoleWorkflow.RenderMenu(breadcrumbs, turnOptions, headerSuffix: $"{Name} — £{me.Cash}");

        var choice = ReadChoice(1, validActions.Count);
        return Task.FromResult(validActions[choice - 1]);
    }

    private GameAction ChooseManagementAction(
        AccountSnapshot me,
        GameView view,
        IReadOnlyList<GameAction> validActions,
        GameAction.EndTurnManagement endMgmt)
    {
        var groups = new List<(string Label, List<GameAction> Actions)>
        {
            ("Build houses/hotels", validActions.OfType<GameAction.BuildHouse>().Cast<GameAction>().ToList()),
            ("Sell houses/hotels", validActions.OfType<GameAction.SellHouse>().Cast<GameAction>().ToList()),
            ("Mortgage properties", validActions.OfType<GameAction.MortgageProperty>().Cast<GameAction>().ToList()),
            ("Unmortgage / remortgage properties", validActions.OfType<GameAction.UnmortgageProperty>().Cast<GameAction>().ToList()),
        }
        .Where(g => g.Actions.Count > 0)
        .ToList();

        while (true)
        {
            var selectedGroup = _activeSubmenu is not null
                ? groups.FirstOrDefault(g => g.Label == _activeSubmenu)
                : default;

            if (selectedGroup.Actions is null)
            {
                _activeSubmenu = null;
                var tradeTargets = view.Players
                    .Where(p => p.Id != me.Id && !p.IsBankrupt)
                    .ToList();

                // If our last proposal just came back rejected, offer a single inline Revise/Done prompt
                if (_proposalPendingOutcome && _currentProposal is not null)
                {
                    _proposalPendingOutcome = false;
                    var prevTarget = tradeTargets.FirstOrDefault(t => t.Id == _currentProposal.TargetPlayerId);
                    var looksUnchanged = prevTarget is not null
                        && _currentProposal.OfferedPositions.All(p => me.OwnedPositions.Contains(p))
                        && _currentProposal.RequestedPositions.All(p => prevTarget.OwnedPositions.Contains(p))
                        && me.Cash == _lastProposalMeCash;

                    if (looksUnchanged)
                    {
                        Console.Write("  [1] Revise offer  [2] Done: ");
                        var next = ReadLineOrEscape()?.Trim();
                        if (next == "1")
                        {
                            if (!Console.IsInputRedirected)
                            {
                                Console.SetCursorPosition(0, _lastProposalTop);
                                Console.Write(Ansi.ClearToEnd);
                            }
                            var revised = BuildTradeProposal(me, tradeTargets, view, forceRefine: true);
                            if (revised is not null)
                                return revised;
                        }
                        else
                        {
                            _currentProposal = null;
                            if (!Console.IsInputRedirected)
                            {
                                Console.SetCursorPosition(0, _lastProposalTop);
                                Console.Write(Ansi.ClearToEnd);
                            }
                        }
                    }
                    else
                    {
                        _currentProposal = null;
                    }
                }

                var canTrade = tradeTargets.Count > 0 &&
                    (me.OwnedPositions.Any(pos => IsTradeable(view, pos)) ||
                     tradeTargets.Any(t => t.OwnedPositions.Any(pos => IsTradeable(view, pos))));

                var acceptTrade = validActions.OfType<GameAction.AcceptTrade>().FirstOrDefault();
        var isRevisedIncoming = false;
        if (acceptTrade is not null && acceptTrade.FromPlayerId is AccountId fromId)
        {
            var fromName = view.GetPlayer(fromId).Name;
            var offerKey = $"{fromId}:{string.Join(",", acceptTrade.OfferedPositions ?? [])}:{string.Join(",", acceptTrade.RequestedPositions ?? [])}";
            if (_lastIncomingKey == offerKey && (_lastIncomingRequestedCash > 0 || _lastIncomingOfferedCash > 0))
            {
                isRevisedIncoming = true;
                if (_lastIncomingRequestedCash > 0)
                    _rejectedIncomingRequests.Add($"£{_lastIncomingRequestedCash}");
                if (_lastIncomingOfferedCash > 0)
                    _rejectedIncomingOffers.Add($"£{_lastIncomingOfferedCash}");
                if (!Console.IsInputRedirected && _lastIncomingLines > 0)
                    Console.Write(Ansi.ClearLinesUp(_lastIncomingLines));
            }
            else
            {
                _lastIncomingKey = offerKey;
                _rejectedIncomingRequests.Clear();
                _rejectedIncomingOffers.Clear();
                _lastIncomingLines = 0;
            }
            _lastIncomingRequestedCash = acceptTrade.RequestedCash;
            _lastIncomingOfferedCash = acceptTrade.OfferedCash;

            var rejectedHistory = new List<string>();
            if (isRevisedIncoming && _rejectedIncomingOffers.Count > 0)
                rejectedHistory.Add($"their offer: {string.Join(", ", _rejectedIncomingOffers)}");
            if (isRevisedIncoming && _rejectedIncomingRequests.Count > 0)
                rejectedHistory.Add($"their request: {string.Join(", ", _rejectedIncomingRequests)}");

            var flowLines = FormatTradeFlow(
                me.Name,
                fromName,
                offeredCash: acceptTrade.RequestedCash,
                requestedCash: acceptTrade.OfferedCash,
                offeredProps: (acceptTrade.RequestedPositions ?? []).Select(p => view.Tiles[p].Name).ToList(),
                requestedProps: (acceptTrade.OfferedPositions ?? []).Select(p => view.Tiles[p].Name).ToList(),
                offeredPrices: (acceptTrade.RequestedPositions ?? []).Select(p => view.Tiles[p].Price).ToList(),
                requestedPrices: (acceptTrade.OfferedPositions ?? []).Select(p => view.Tiles[p].Price).ToList());

            Console.WriteLine($"\n{ConsoleWorkflow.FormatBreadcrumbs(["Incoming Trade", fromName])}\n");
            foreach (var line in flowLines)
                Console.WriteLine(line);
            var incomingNotes = GetMonopolyNotes(view, me, view.GetPlayer(fromId), acceptTrade.OfferedPositions ?? [], acceptTrade.RequestedPositions ?? []);
            foreach (var note in incomingNotes)
                Console.WriteLine($"  {note}");
            if (rejectedHistory.Count > 0)
                Console.WriteLine($"  (rejected: {string.Join("; ", rejectedHistory)})");
            // header(3) + flow + notes + rejected + blank(1) + options + blank(1) + Choose(1) + rejection feedback(1)
            _lastIncomingLines = 3 + flowLines.Count + incomingNotes.Count + (rejectedHistory.Count > 0 ? 1 : 0) + 1 + validActions.Count + 2 + 1;
        }
        else
        {
            _lastIncomingKey = null;
            _rejectedIncomingRequests.Clear();
            _rejectedIncomingOffers.Clear();
            _lastIncomingRequestedCash = 0;
            _lastIncomingOfferedCash = 0;
            _lastIncomingLines = 0;
        }

                var continueLabel = me.InJail ? "Continue" : "Continue / Roll dice";
                var mgmtOptions = new List<string> { $"[1] {continueLabel}" };
                var nextIdx = 2;
                for (var i = 0; i < groups.Count; i++)
                {
                    mgmtOptions.Add($"[{nextIdx++}] {groups[i].Label} ({groups[i].Actions.Count})");
                }

                int? tradeOptionIdx = null;
                if (canTrade)
                {
                    tradeOptionIdx = nextIdx;
                    mgmtOptions.Add($"[{nextIdx++}] Propose trade");
                }

                var turnTop = ConsoleWorkflow.RenderMenu(["Turn"], mgmtOptions, headerSuffix: $"{Name} — £{me.Cash}");
                var choice = ReadChoice(1, nextIdx - 1);
                if (choice == 1)
                {
                    if (me.InJail)
                        ConsoleWorkflow.ClearFrom(turnTop);
                    return endMgmt;
                }

                if (tradeOptionIdx is int tIdx && choice == tIdx)
                {
                    ConsoleWorkflow.ClearFrom(turnTop);
                    var proposal = BuildTradeProposal(me, tradeTargets, view);
                    if (proposal is not null)
                    {
                        return proposal;
                    }
                    ConsoleWorkflow.ClearFrom(turnTop);
                    continue;
                }

                selectedGroup = groups[choice - 2];
                _activeSubmenu = selectedGroup.Label;
                ConsoleWorkflow.ClearFrom(turnTop);
            }

            if (_lastSubmenuTop is int subTop)
                ConsoleWorkflow.ClearFrom(subTop);
            if (selectedGroup.Label == "Unmortgage / remortgage properties" && !Console.IsInputRedirected)
            {
                var picked = PickUnmortgageActions(me, selectedGroup.Actions, view);
                if (picked is { Count: > 0 })
                {
                    foreach (var act in picked)
                        _pendingActions.Enqueue(act);
                    _activeSubmenu = null;
                    _lastSubmenuTop = null;
                    return _pendingActions.Dequeue();
                }
                _activeSubmenu = null;
                _lastSubmenuTop = null;
                continue;
            }
            if (selectedGroup.Label == "Mortgage properties" && !Console.IsInputRedirected)
            {
                var picked = PickLiquidationActions(me, selectedGroup.Actions, view);
                if (picked is { Count: > 0 })
                {
                    foreach (var act in picked)
                        _pendingActions.Enqueue(act);
                    _activeSubmenu = null;
                    _lastSubmenuTop = null;
                    return _pendingActions.Dequeue();
                }
                _activeSubmenu = null;
                _lastSubmenuTop = null;
                continue;
            }
            var subOptions = new List<string> { "[0] Back" };
            for (var i = 0; i < selectedGroup.Actions.Count; i++)
                subOptions.Add($"[{i + 1}] {Describe(selectedGroup.Actions[i], view)}");
            _lastSubmenuTop = ConsoleWorkflow.RenderMenu(["Turn", selectedGroup.Label], subOptions, headerSuffix: $"£{me.Cash}");

            var subChoice = ReadChoiceOrEscape(0, selectedGroup.Actions.Count);
            if (subChoice is null or 0)
            {
                if (_lastSubmenuTop is int clearTop)
                    ConsoleWorkflow.ClearFrom(clearTop);
                _activeSubmenu = null;
                _lastSubmenuTop = null;
                continue;
            }

            return selectedGroup.Actions[subChoice.Value - 1];
        }
    }

    private GameAction.ProposeTrade? BuildTradeProposal(
        AccountSnapshot me,
        List<AccountSnapshot> targets,
        GameView view,
        bool forceRefine = false)
    {
        targets = targets.Where(p => p.Type == AccountType.Player).ToList();
        AccountSnapshot? target = null;
        var offeredProps = new List<int>();
        var requestedProps = new List<int>();
        var offeredCash = 0;
        var requestedCash = 0;
        var refineOnly = false;
        _lastProposalTop = 0;

        // Offer to refine the previous trade proposal only if it's still valid (e.g. after a rejection)
        if (_currentProposal is not null
            && targets.FirstOrDefault(t => t.Id == _currentProposal.TargetPlayerId) is AccountSnapshot prevTarget
            && _currentProposal.RequestedPositions.All(p => prevTarget.OwnedPositions.Contains(p))
            && _currentProposal.OfferedPositions.All(p => me.OwnedPositions.Contains(p)))
        {
            if (forceRefine)
            {
                target = prevTarget;
                offeredProps = _currentProposal.OfferedPositions.Where(p => me.OwnedPositions.Contains(p)).ToList();
                requestedProps = _currentProposal.RequestedPositions.Where(p => prevTarget.OwnedPositions.Contains(p)).ToList();
                offeredCash = Math.Clamp(_currentProposal.OfferedCash, 0, me.Cash);
                requestedCash = Math.Clamp(_currentProposal.RequestedCash, 0, prevTarget.Cash);
                refineOnly = true;
            }
            else
            {
                Console.WriteLine("\n--- Refine previous trade? ---");
                Console.WriteLine($"  To {prevTarget.Name}: offer {FormatItems(_currentProposal.OfferedCash, _currentProposal.OfferedPositions.ToList(), view)} for {FormatItems(_currentProposal.RequestedCash, _currentProposal.RequestedPositions.ToList(), view)}");
                Console.Write("  [1] Refine this offer  [2] New trade  [0/Esc] Cancel: ");
                var refine = ReadLineOrEscape();
                if (refine is null || refine.Trim() == "0")
                {
                    Console.WriteLine("Trade cancelled.");
                    return null;
                }
                if (refine.Trim() == "1")
                {
                    target = prevTarget;
                    offeredProps = _currentProposal.OfferedPositions.Where(p => me.OwnedPositions.Contains(p)).ToList();
                    requestedProps = _currentProposal.RequestedPositions.Where(p => prevTarget.OwnedPositions.Contains(p)).ToList();
                    offeredCash = Math.Clamp(_currentProposal.OfferedCash, 0, me.Cash);
                    requestedCash = Math.Clamp(_currentProposal.RequestedCash, 0, prevTarget.Cash);
                    refineOnly = true;
                }
            }
        }

        GameAction.ProposeTrade? result = null;
        var wf = new ConsoleWorkflow();
        var headerTop = 0;

        void RedrawFlowHeader(params string[] trail)
        {
            if (target is null)
                return;
            if (!Console.IsInputRedirected)
            {
                Console.SetCursorPosition(0, headerTop);
                Console.Write(Ansi.ClearToEnd);
            }
            if (trail.Length > 0)
            {
                Console.WriteLine(ConsoleWorkflow.FormatBreadcrumbs(trail));
            }
            var flowLines = FormatTradeFlow(
                me.Name,
                target.Name,
                offeredCash,
                requestedCash,
                offeredProps.Select(p => view.Tiles[p].Name).ToList(),
                requestedProps.Select(p => view.Tiles[p].Name).ToList(),
                offeredProps.Select(p => view.Tiles[p].Price).ToList(),
                requestedProps.Select(p => view.Tiles[p].Price).ToList());
            if (flowLines.Count > 0)
            {
                Console.WriteLine();
                foreach (var line in flowLines)
                    Console.WriteLine(line);
            }
            Console.WriteLine();
        }

        string[] GetBaseCrumbs() => refineOnly ? ["Propose Trade"] : ["Propose Trade", target?.Name ?? "Counterparty"];

        if (!refineOnly)
        {
            wf.AddStep("target", () =>
            {
                var options = new List<string> { "[0] Cancel" };
                var byNumber = new Dictionary<int, AccountSnapshot>();
                var allPlayers = view.Players.ToList();
                var cashWidth = targets.Count > 0 ? targets.Max(t => t.Cash.ToString().Length) : 0;
                foreach (var t in targets)
                {
                    var seatNumber = allPlayers.FindIndex(p => p.Id == t.Id) + 1;
                    byNumber[seatNumber] = t;
                    options.Add($"[{seatNumber}] {t.Name} (£{t.Cash.ToString().PadLeft(cashWidth)}, {t.OwnedPositions.Count} props)");
                }
                ConsoleWorkflow.RenderMenu(["Propose Trade", "Counterparty"], options);
                var lines = 3 + options.Count;

                var allowedKeys = string.Join(", ", byNumber.Keys.OrderBy(k => k));
                target = null;
                while (target is null)
                {
                    Console.Write($"Choose ({allowedKeys}): "); lines++;
                    var input = ReadLineOrEscape();
                    if (input is null || input.Trim() == "0")
                    {
                        return (StepOutcome.Cancel, lines);
                    }
                    if (int.TryParse(input.Trim(), out var num))
                        byNumber.TryGetValue(num, out target);
                    if (target is null)
                    {
                        Console.WriteLine($"Please enter 0, Esc, or one of: {allowedKeys}."); lines++;
                    }
                }
                if (!Console.IsInputRedirected)
                {
                    Console.Write(Ansi.ClearLinesUp(lines));
                    headerTop = Console.CursorTop;
                }
                Console.WriteLine($"--- Trade Proposal for {target.Name} ---");
                return (StepOutcome.Next, 1);
            });
        }
        else if (!Console.IsInputRedirected)
        {
            headerTop = Math.Min(_lastProposalTop > 0 ? _lastProposalTop : Console.CursorTop, Math.Max(0, Console.WindowHeight - 1));
        }

        wf.AddStep("offerProps", () =>
        {
            RedrawFlowHeader([.. GetBaseCrumbs(), "Offer"]);
            var myTradeable = me.OwnedPositions.Where(pos => IsTradeable(view, pos)).OrderBy(p => p).ToList();
            var picked = PickProperties("Your property to offer", myTradeable, view, offeredProps);
            if (picked is null)
                return (StepOutcome.Back, 0); // PickProperties clears itself on Esc
            offeredProps = picked;
            return (StepOutcome.Next, myTradeable.Count > 0 ? 2 : 0);
        });

        wf.AddStep("requestProps", () =>
        {
            RedrawFlowHeader([.. GetBaseCrumbs(), "Offer", "Request"]);
            var theirTradeable = target!.OwnedPositions.Where(pos => IsTradeable(view, pos)).OrderBy(p => p).ToList();
            var picked = PickProperties($"{target.Name}'s property to request", theirTradeable, view, requestedProps, requireSelection: offeredProps.Count == 0);
            if (picked is null)
                return (StepOutcome.Back, 0); // PickProperties clears itself on Esc
            requestedProps = picked;
            return (StepOutcome.Next, theirTradeable.Count > 0 ? 2 : 0);
        });

        wf.AddStep("offerCash", () =>
        {
            RedrawFlowHeader([.. GetBaseCrumbs(), "Offer", "Request", "Cash offer"]);
            Console.Write($"Cash to offer (0-{me.Cash}, Enter={offeredCash}): ");
            var ocInput = ReadLineOrEscape();
            if (ocInput is null || ocInput.Trim().Equals("c", StringComparison.OrdinalIgnoreCase))
                return (StepOutcome.Back, 1);
            ocInput = ocInput.Trim();
            if (!string.IsNullOrEmpty(ocInput) && int.TryParse(ocInput, out var oc))
                offeredCash = Math.Clamp(oc, 0, me.Cash);
            return (StepOutcome.Next, 1);
        });

        var backingFromConfirm = false;
        wf.AddStep("requestCash", () =>
        {
            if (offeredCash > 0)
            {
                requestedCash = 0;
                if (backingFromConfirm)
                {
                    backingFromConfirm = false;
                    return (StepOutcome.Back, 0);
                }
                return (StepOutcome.Next, 0);
            }
            backingFromConfirm = false;
            RedrawFlowHeader([.. GetBaseCrumbs(), "Offer", "Request", "Cash offer", "Cash request"]);
            var lines = 0;
            Console.Write($"Cash to request (0-{target!.Cash}, Enter={requestedCash}): "); lines++;
            var rcInput = ReadLineOrEscape();
            if (rcInput is null || rcInput.Trim().Equals("c", StringComparison.OrdinalIgnoreCase))
                return (StepOutcome.Back, lines);
            rcInput = rcInput.Trim();
            if (!string.IsNullOrEmpty(rcInput) && int.TryParse(rcInput, out var rc))
                requestedCash = Math.Clamp(rc, 0, target.Cash);

            var hasOffer = offeredCash > 0 || offeredProps.Count > 0;
            var hasRequest = requestedCash > 0 || requestedProps.Count > 0;
            if (!hasOffer || !hasRequest)
            {
                Console.WriteLine("Both sides must offer something. Press Esc to adjust."); lines++;
                return (StepOutcome.Back, lines);
            }
            return (StepOutcome.Next, lines);
        });

        wf.AddStep("confirm", () =>
        {
            string[] confirmCrumbs = offeredCash > 0
                ? [.. GetBaseCrumbs(), "Offer", "Request", "Cash offer", "Confirm"]
                : [.. GetBaseCrumbs(), "Offer", "Request", "Cash offer", "Cash request", "Confirm"];
            RedrawFlowHeader(confirmCrumbs);
            var lines = 0;
            while (true)
            {
                Console.Write("  [1] Send trade  [0/Esc] Back: "); lines++;
                var confirm = ReadLineOrEscape();
                if (confirm is null || confirm.Trim() == "0")
                {
                    backingFromConfirm = true;
                    return (StepOutcome.Back, lines);
                }
                if (confirm.Trim() == "1")
                {
                    result = new GameAction.ProposeTrade(target!.Id, offeredCash, requestedCash, offeredProps, requestedProps);
                    _currentProposal = result;
                    _proposalPendingOutcome = true;
                    _lastProposalMeCash = me.Cash;
                    return (StepOutcome.Complete, lines);
                }
                Console.WriteLine("Please enter 1 to send, or 0/Esc to go back."); lines++;
            }
        });

        var completed = wf.Run();
        _lastProposalTop = completed && wf.StartTopOf("offerProps") is int top ? top : 0;
        return completed ? result : null;
    }

    private static List<string> GetMonopolyNotes(
        GameView view,
        AccountSnapshot me,
        AccountSnapshot other,
        IReadOnlyList<int> receivedPositions,
        IReadOnlyList<int> givenPositions)
    {
        var notes = new List<string>();
        foreach (var group in receivedPositions.Select(p => view.Tiles[p].ColorGroup).Where(g => g != ColorGroup.None).Distinct())
        {
            var groupPos = view.Tiles.Where(t => t.ColorGroup == group).Select(t => t.Position).ToList();
            if (groupPos.All(p => me.OwnedPositions.Contains(p) || receivedPositions.Contains(p))
                && !groupPos.All(p => me.OwnedPositions.Contains(p)))
            {
                notes.Add($"{Ansi.BrightGreen}★ Completes your {ColorGroupPill(group)} monopoly!{Ansi.Reset}");
            }
        }
        foreach (var group in givenPositions.Select(p => view.Tiles[p].ColorGroup).Where(g => g != ColorGroup.None).Distinct())
        {
            var groupPos = view.Tiles.Where(t => t.ColorGroup == group).Select(t => t.Position).ToList();
            if (groupPos.All(p => other.OwnedPositions.Contains(p) || givenPositions.Contains(p))
                && !groupPos.All(p => other.OwnedPositions.Contains(p)))
            {
                notes.Add($"{Ansi.BrightRed}⚠ Gives {other.Name} the {ColorGroupPill(group)} monopoly!{Ansi.Reset}");
            }
        }
        return notes;
    }

    private static string ColorGroupPill(ColorGroup group)
    {
        var (bg, fg) = group switch
        {
            ColorGroup.Brown => (94, Ansi.BrightWhite),
            ColorGroup.LightBlue => (117, Ansi.Fg256(16)),
            ColorGroup.Pink => (205, Ansi.Fg256(16)),
            ColorGroup.Orange => (208, Ansi.Fg256(16)),
            ColorGroup.Red => (196, Ansi.BrightWhite),
            ColorGroup.Yellow => (226, Ansi.Fg256(16)),
            ColorGroup.Green => (34, Ansi.Fg256(16)),
            ColorGroup.DarkBlue => (18, Ansi.BrightWhite),
            _ => (238, Ansi.BrightWhite)
        };
        return $"{Ansi.Fg256(bg)}\uE0B6{Ansi.Bg256(bg)}{fg}{group}{Ansi.Reset}{Ansi.Fg256(bg)}\uE0B4{Ansi.Reset}";
    }

    private static string FormatBidOption(int index, int bidAmount, int faceValue, int cash)
    {
        var diff = bidAmount - faceValue;
        var pct = faceValue > 0 ? (int)Math.Round(diff * 100.0 / faceValue) : 0;
        var sign = diff > 0 ? "+" : diff < 0 ? "-" : "";
        var color = diff <= 0 ? Ansi.BrightGreen : Ansi.BrightRed;
        var delta = diff == 0
            ? $"{Ansi.BrightGreen}face value{Ansi.Reset}"
            : $"{color}{sign}£{Math.Abs(diff)} / {sign}{Math.Abs(pct)}% vs face{Ansi.Reset}";
        return $"[{index}] Bid £{bidAmount} (new balance: £{cash - bidAmount}, {delta})";
    }

    private static string FormatItems(int cash, List<int> positions, GameView view)
    {
        var items = new List<string>();
        if (cash > 0) items.Add($"£{cash}");
        items.AddRange(positions.Select(p => view.Tiles[p].Name));
        return items.Count > 0 ? string.Join(", ", items) : "nothing";
    }

    private static List<int>? PickProperties(string prompt, List<int> positions, GameView view, List<int>? preselected = null, bool requireSelection = false)
    {
        var chosen = new List<int>();
        if (positions.Count == 0)
        {
            return chosen;
        }

        if (Console.IsInputRedirected)
        {
            Console.WriteLine($"\n{prompt} (comma-separated numbers, Enter for none, 0/Esc to cancel):");
            for (var i = 0; i < positions.Count; i++)
            {
                var tile = view.Tiles[positions[i]];
                Console.WriteLine($"  [{i + 1}] {tile.Name} (£{tile.Price})");
            }

            var input = ReadLineOrEscape();
            if (input is null || input.Trim() == "0")
                return null;

            input = input.Trim();
            if (string.IsNullOrEmpty(input))
                return chosen;

            foreach (var part in input.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (int.TryParse(part, out var idx) && idx >= 1 && idx <= positions.Count)
                {
                    var pos = positions[idx - 1];
                    if (!chosen.Contains(pos))
                        chosen.Add(pos);
                }
            }

            return chosen;
        }

        var cursor = 0;
        var selected = positions.Select(p => preselected?.Contains(p) == true).ToArray();
        var requiredHint = requireSelection ? " [at least 1 required]" : "";
        Console.WriteLine($"{prompt}{requiredHint} ({Ansi.Key("↑/↓")} move, {Ansi.Key("Space")} toggle, {Ansi.Key("Enter")} confirm, {Ansi.Key("Esc")} cancel):");
        var firstRender = true;

        void RenderList()
        {
            if (!firstRender)
                Console.Write(Ansi.CursorUpLineStart(positions.Count));
            firstRender = false;
            for (var i = 0; i < positions.Count; i++)
            {
                var tile = view.Tiles[positions[i]];
                var pointer = i == cursor ? ">" : " ";
                var box = selected[i] ? "[x]" : "[ ]";
                var line = $"  {pointer} {box} {tile.Name} (£{tile.Price})";
                Console.WriteLine(line.PadRight(Math.Max(line.Length, 48)));
            }
        }

        RenderList();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.UpArrow:
                    cursor = (cursor - 1 + positions.Count) % positions.Count;
                    RenderList();
                    break;
                case ConsoleKey.DownArrow:
                    cursor = (cursor + 1) % positions.Count;
                    RenderList();
                    break;
                case ConsoleKey.Spacebar:
                    selected[cursor] = !selected[cursor];
                    RenderList();
                    break;
                case ConsoleKey.Enter:
                    if (requireSelection && !selected.Any(s => s))
                        break;
                    Console.Write(Ansi.ClearLinesUp(positions.Count));
                    for (var i = 0; i < positions.Count; i++)
                    {
                        if (selected[i])
                            chosen.Add(positions[i]);
                    }
                    var summary = chosen.Count > 0
                        ? string.Join(", ", chosen.Select(p => view.Tiles[p].Name))
                        : "none";
                    Console.WriteLine($"  Selected: {summary}");
                    return chosen;
                case ConsoleKey.Escape:
                    Console.Write(Ansi.ClearLinesUp(positions.Count + 1));
                    return null;
            }
        }
    }

    private static List<GameAction>? PickUnmortgageActions(
        AccountSnapshot me,
        List<GameAction> options,
        GameView view)
    {
        var cursor = 0;
        var selected = new bool[options.Count];
        var top = Console.IsInputRedirected ? 0 : Console.CursorTop;
        Console.WriteLine($"\n{ConsoleWorkflow.FormatBreadcrumbs(["Turn", "Unmortgage"])}  £{me.Cash} ({Ansi.Key("↑/↓")} move, {Ansi.Key("Space")} toggle, {Ansi.Key("Enter")} confirm, {Ansi.Key("Esc")} back)\n");
        var firstRender = true;

        static int Cost(GameAction action, GameView v) => action is GameAction.UnmortgageProperty u
            ? (int)Math.Ceiling(v.Tiles[u.Position].MortgageValue * 1.1)
            : 0;

        var described = options.Select(o =>
        {
            var d = Describe(o, view);
            if (d.StartsWith("Unmortgage ", StringComparison.Ordinal))
                d = d["Unmortgage ".Length..];
            var idx = d.IndexOf(" (", StringComparison.Ordinal);
            return idx >= 0 ? (Label: d[..idx], Note: d[(idx + 1)..]) : (Label: d, Note: "");
        }).ToList();
        var labelWidth = described.Max(x => x.Label.Length);
        var colWidth = 8 + labelWidth + 2 + described.Max(x => x.Note.Length) + 2;
        var availRows = Console.WindowHeight - Console.CursorTop - 3;
        var (cols, rows) = ConsoleWorkflow.ComputeGridLayout(options.Count, availRows, Console.WindowWidth, colWidth);

        void Render()
        {
            if (!firstRender)
                Console.Write(Ansi.CursorUpLineStart(rows + 1));
            firstRender = false;
            var total = options.Where((_, idx) => selected[idx]).Sum(a => Cost(a, view));
            for (var r = 0; r < rows; r++)
            {
                var sb = new System.Text.StringBuilder();
                for (var c = 0; c < cols; c++)
                {
                    var i = c * rows + r;
                    if (i >= options.Count) break;
                    var pointer = i == cursor ? ">" : " ";
                    var box = selected[i] ? "[x]" : "[ ]";
                    var (label, note) = described[i];
                    var cell = note.Length > 0
                        ? $"  {pointer} {box} {label.PadRight(labelWidth)}  {note}"
                        : $"  {pointer} {box} {label}";
                    sb.Append(c < cols - 1 ? cell.PadRight(colWidth) : cell);
                }
                Console.WriteLine(sb.ToString());
            }
            var remaining = me.Cash - total;
            var footerColor = remaining >= 0 ? Ansi.BrightGreen : Ansi.BrightRed;
            var footer = $"  Selected cost: £{total} ({footerColor}new balance: £{remaining}{Ansi.Reset})";
            Console.WriteLine(footer.PadRight(Math.Max(footer.Length, 60)));
        }

        Render();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.UpArrow:
                    cursor = (cursor - 1 + options.Count) % options.Count;
                    Render();
                    break;
                case ConsoleKey.DownArrow:
                    cursor = (cursor + 1) % options.Count;
                    Render();
                    break;
                case ConsoleKey.LeftArrow when cursor - rows >= 0:
                    cursor -= rows;
                    Render();
                    break;
                case ConsoleKey.RightArrow when cursor + rows < options.Count:
                    cursor += rows;
                    Render();
                    break;
                case ConsoleKey.Spacebar:
                    selected[cursor] = !selected[cursor];
                    Render();
                    break;
                case ConsoleKey.Enter:
                    var totalCost = options.Where((_, i) => selected[i]).Sum(a => Cost(a, view));
                    if (totalCost > me.Cash)
                        break;
                    ConsoleWorkflow.ClearFrom(top);
                    return options.Where((_, i) => selected[i]).ToList();
                case ConsoleKey.Escape:
                    ConsoleWorkflow.ClearFrom(top);
                    return null;
            }
        }
    }

    private static List<GameAction>? PickLiquidationActions(
        AccountSnapshot me,
        List<GameAction> options,
        GameView view,
        string label = "Mortgage",
        int shortfall = 0)
    {
        var cursor = 0;
        var selected = new bool[options.Count];
        var top = Console.IsInputRedirected ? 0 : Console.CursorTop;
        Console.WriteLine($"\n{ConsoleWorkflow.FormatBreadcrumbs(["Turn", label])}  £{me.Cash} ({Ansi.Key("↑/↓")} move, {Ansi.Key("Space")} toggle, {Ansi.Key("Enter")} confirm, {Ansi.Key("Esc")} back)\n");
        var firstRender = true;

        static int Proceeds(GameAction action, GameView v) => action switch
        {
            GameAction.SellHouse s => v.Tiles[s.Position].HouseCost / 2,
            GameAction.MortgageProperty m => v.Tiles[m.Position].MortgageValue,
            _ => 0
        };

        static int VisibleLen(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\x1b\[[0-9;]*m", "").Length;

        var described = options.Select(o =>
        {
            var d = Describe(o, view);
            if (o is GameAction.SellHouse sh)
            {
                var icon = view.GetProperty(sh.Position).Houses == 5
                    ? $"{Ansi.BrightRed}⌂{Ansi.Reset}"
                    : $"{Ansi.BrightGreen}⌂{Ansi.Reset}";
                d = $"Sell {icon} {view.Tiles[sh.Position].Name} (+£{view.Tiles[sh.Position].HouseCost / 2})";
            }
            else if (label != "Raise funds" && d.StartsWith("Mortgage ", StringComparison.Ordinal))
            {
                d = d["Mortgage ".Length..];
            }
            var idx = d.IndexOf(" (", StringComparison.Ordinal);
            return idx >= 0 ? (Label: d[..idx], Note: d[(idx + 1)..]) : (Label: d, Note: "");
        }).ToList();
        var labelWidth = described.Max(x => VisibleLen(x.Label));
        var colWidth = 8 + labelWidth + 2 + described.Max(x => x.Note.Length) + 2;
        var availRows = Console.WindowHeight - Console.CursorTop - 3;
        var (cols, rows) = ConsoleWorkflow.ComputeGridLayout(options.Count, availRows, Console.WindowWidth, colWidth);

        void Render()
        {
            if (!firstRender)
                Console.Write(Ansi.CursorUpLineStart(rows + 1));
            firstRender = false;
            var total = options.Where((_, idx) => selected[idx]).Sum(a => Proceeds(a, view));
            for (var r = 0; r < rows; r++)
            {
                var sb = new System.Text.StringBuilder();
                for (var c = 0; c < cols; c++)
                {
                    var i = c * rows + r;
                    if (i >= options.Count) break;
                    var pointer = i == cursor ? ">" : " ";
                    var box = selected[i] ? "[x]" : "[ ]";
                    var (itemLabel, note) = described[i];
                    var pad = new string(' ', Math.Max(0, labelWidth - VisibleLen(itemLabel)));
                    var cell = note.Length > 0
                        ? $"  {pointer} {box} {itemLabel}{pad}  {note}"
                        : $"  {pointer} {box} {itemLabel}";
                    sb.Append(c < cols - 1 ? cell + new string(' ', Math.Max(0, colWidth - VisibleLen(cell))) : cell);
                }
                Console.WriteLine(sb.ToString());
            }
            var statusText = shortfall > 0
                ? total >= shortfall
                    ? $" — {Ansi.BrightGreen}covered!{Ansi.Reset}"
                    : $" — {Ansi.BrightRed}shortfall: £{shortfall - total}{Ansi.Reset}"
                : "";
            var footer = $"  Selected proceeds: +£{total} ({Ansi.BrightGreen}new balance: £{me.Cash + total}{Ansi.Reset}{statusText})";
            Console.WriteLine($"{footer}{Ansi.ClearToEnd}");
        }

        Render();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.UpArrow:
                    cursor = (cursor - 1 + options.Count) % options.Count;
                    Render();
                    break;
                case ConsoleKey.DownArrow:
                    cursor = (cursor + 1) % options.Count;
                    Render();
                    break;
                case ConsoleKey.LeftArrow when cursor - rows >= 0:
                    cursor -= rows;
                    Render();
                    break;
                case ConsoleKey.RightArrow when cursor + rows < options.Count:
                    cursor += rows;
                    Render();
                    break;
                case ConsoleKey.Spacebar:
                    selected[cursor] = !selected[cursor];
                    Render();
                    break;
                case ConsoleKey.Enter:
                    ConsoleWorkflow.ClearFrom(top);
                    var chosen = new List<GameAction>();
                    for (var i = 0; i < options.Count; i++)
                    {
                        if (selected[i]) chosen.Add(options[i]);
                    }
                    return chosen;
                case ConsoleKey.Escape:
                    ConsoleWorkflow.ClearFrom(top);
                    return null;
            }
        }
    }

    private static string? ReadLineOrEscape()
    {
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine();
        }

        var buffer = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Escape)
            {
                Console.WriteLine();
                return null;
            }
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return buffer.ToString();
            }
            if (key.Key == ConsoleKey.Backspace)
            {
                if (buffer.Length > 0)
                {
                    buffer.Length--;
                    Console.Write("\b \b");
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                buffer.Append(key.KeyChar);
                Console.Write(key.KeyChar);
            }
        }
    }

    private static int? ReadChoiceOrEscape(int min, int max)
    {
        Console.WriteLine();
        string? invalid = null;
        while (true)
        {
            var errSuffix = invalid is not null ? $" [{Ansi.BrightRed}{invalid}{Ansi.Reset}]" : "";
            Console.Write($"Choose ({min}-{max}){errSuffix}: ");
            var input = ReadLineOrEscape();
            if (input is null)
                return null;
            var trimmed = input.Trim();
            if (int.TryParse(trimmed, out var choice) && choice >= min && choice <= max)
                return choice;

            invalid = string.IsNullOrEmpty(trimmed) ? "?" : trimmed;
            if (!Console.IsInputRedirected)
                Console.Write($"{Ansi.CursorUpLineStart(1)}{Ansi.ClearToEnd}");
        }
    }

    private static int ReadChoice(int min, int max)
    {
        Console.WriteLine();
        string? invalid = null;
        while (true)
        {
            var errSuffix = invalid is not null ? $" [{Ansi.BrightRed}{invalid}{Ansi.Reset}]" : "";
            Console.Write($"Choose ({min}-{max}){errSuffix}: ");
            var input = ReadLineOrEscape();
            if (input is null)
            {
                if (!Console.IsInputRedirected)
                    Console.Write($"{Ansi.CursorUpLineStart(1)}{Ansi.ClearToEnd}");
                continue;
            }
            var trimmed = input.Trim();
            if (int.TryParse(trimmed, out var choice) && choice >= min && choice <= max)
            {
                return choice;
            }

            invalid = string.IsNullOrEmpty(trimmed) ? "?" : trimmed;
            if (!Console.IsInputRedirected)
                Console.Write($"{Ansi.CursorUpLineStart(1)}{Ansi.ClearToEnd}");
        }
    }

    private static string Describe(GameAction action, GameView view) => action switch
    {
        GameAction.BuyProperty buy => $"Buy {view.Tiles[buy.Position].Name} for £{view.Tiles[buy.Position].Price}",
        GameAction.DeclineProperty decline => $"Decline {view.Tiles[decline.Position].Name}",
        GameAction.PayJailFine => "Pay £50 fine to leave Jail",
        GameAction.UseGetOutOfJailFreeCard => "Use Get Out of Jail Free card",
        GameAction.RollForJailDouble => "Roll for a double to leave Jail",
        GameAction.BuildHouse build => $"Build house/hotel on {view.Tiles[build.Position].Name} (£{view.Tiles[build.Position].HouseCost})",
        GameAction.SellHouse sell => $"Sell house/hotel on {view.Tiles[sell.Position].Name} (+£{view.Tiles[sell.Position].HouseCost / 2})",
        GameAction.MortgageProperty m => $"Mortgage {view.Tiles[m.Position].Name} (+£{view.Tiles[m.Position].MortgageValue})",
        GameAction.UnmortgageProperty u => $"Unmortgage {view.Tiles[u.Position].Name} (£{(int)Math.Ceiling(view.Tiles[u.Position].MortgageValue * 1.1)})",
        GameAction.PlaceBid b => $"Bid £{b.Amount} for {view.Tiles[b.Position].Name}",
        GameAction.PassAuction p => $"Pass on {view.Tiles[p.Position].Name}",
        GameAction.PayIncomeTaxFlat f => $"Pay flat £{f.Amount}",
        GameAction.PayIncomeTaxPercent pct => $"Pay 10% (£{pct.Amount})",
        GameAction.AcceptTrade => "Accept trade",
        GameAction.RejectTrade => "Reject trade",
        GameAction.EndTurnManagement => "Continue / Roll dice",
        GameAction.DeclareBankruptcy => "Declare bankruptcy",
        _ => action.ToString()
    };
}
