using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;

namespace Monopoly.ConsoleApp;

public sealed class HumanConsolePersona(string name, string token) : IPlayerPersona
{
    private string? _activeSubmenu;
    private int _lastSubmenuLines;
    private readonly Queue<GameAction> _pendingActions = [];
    private GameAction.ProposeTrade? _lastTrade;
    private string? _lastIncomingKey;
    private readonly List<string> _rejectedIncomingRequests = [];
    private readonly List<string> _rejectedIncomingOffers = [];
    private int _lastIncomingRequestedCash;
    private int _lastIncomingOfferedCash;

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
            return Task.FromResult(ChooseManagementAction(me, view, validActions, endMgmt));
        }

        // Survival / debt liquidation mode: allow multi-selecting all sells/mortgages up front
        var bankrupt = validActions.OfType<GameAction.DeclareBankruptcy>().FirstOrDefault();
        var liquidateOptions = validActions
            .Where(a => a is GameAction.SellHouse or GameAction.MortgageProperty)
            .ToList();
        if (bankrupt is not null && liquidateOptions.Count > 0 && !Console.IsInputRedirected)
        {
            var picked = PickLiquidationActions(me, liquidateOptions, view);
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
                if (!Console.IsInputRedirected)
                    Console.Write("\x1b[10A\r\x1b[J");
            }
            else
            {
                _lastIncomingKey = offerKey;
                _rejectedIncomingRequests.Clear();
                _rejectedIncomingOffers.Clear();
            }
            _lastIncomingRequestedCash = acceptTrade.RequestedCash;
            _lastIncomingOfferedCash = acceptTrade.OfferedCash;

            var offeredItems = new List<string>();
            if (acceptTrade.OfferedCash > 0) offeredItems.Add($"£{acceptTrade.OfferedCash}");
            if (acceptTrade.OfferedPositions is { Count: > 0 })
                offeredItems.AddRange(acceptTrade.OfferedPositions.Select(p => view.Tiles[p].Name));

            var requestedItems = new List<string>();
            if (acceptTrade.RequestedCash > 0) requestedItems.Add($"£{acceptTrade.RequestedCash}");
            if (acceptTrade.RequestedPositions is { Count: > 0 })
                requestedItems.AddRange(acceptTrade.RequestedPositions.Select(p => view.Tiles[p].Name));

            var rejectedOfferSuffix = isRevisedIncoming && _rejectedIncomingOffers.Count > 0
                ? $" (rejected: {string.Join(", ", _rejectedIncomingOffers)})"
                : "";
            var rejectedSuffix = isRevisedIncoming && _rejectedIncomingRequests.Count > 0
                ? $" (rejected: {string.Join(", ", _rejectedIncomingRequests)})"
                : "";

            Console.WriteLine($"\n=== Trade Offer from {fromName} ===");
            Console.WriteLine($"  They offer:   {(offeredItems.Count > 0 ? string.Join(", ", offeredItems) : "nothing")}{rejectedOfferSuffix}");
            Console.WriteLine($"  They request: {(requestedItems.Count > 0 ? string.Join(", ", requestedItems) : "nothing")}{rejectedSuffix}");
        }
        else
        {
            _lastIncomingKey = null;
            _rejectedIncomingRequests.Clear();
            _rejectedIncomingOffers.Clear();
            _lastIncomingRequestedCash = 0;
            _lastIncomingOfferedCash = 0;
        }

        Console.WriteLine($"\n>>> Your turn, {Name} ({Token}) — £{me.Cash} <<<");
        for (var i = 0; i < validActions.Count; i++)
        {
            Console.WriteLine($"  [{i + 1}] {Describe(validActions[i], view)}");
        }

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
                var canTrade = tradeTargets.Count > 0 &&
                    (me.OwnedPositions.Any(pos => view.GetProperty(pos).Houses == 0) ||
                     tradeTargets.Any(t => t.OwnedPositions.Any(pos => view.GetProperty(pos).Houses == 0)));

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
                if (!Console.IsInputRedirected)
                    Console.Write("\x1b[10A\r\x1b[J");
            }
            else
            {
                _lastIncomingKey = offerKey;
                _rejectedIncomingRequests.Clear();
                _rejectedIncomingOffers.Clear();
            }
            _lastIncomingRequestedCash = acceptTrade.RequestedCash;
            _lastIncomingOfferedCash = acceptTrade.OfferedCash;

            var offeredItems = new List<string>();
            if (acceptTrade.OfferedCash > 0) offeredItems.Add($"£{acceptTrade.OfferedCash}");
            if (acceptTrade.OfferedPositions is { Count: > 0 })
                offeredItems.AddRange(acceptTrade.OfferedPositions.Select(p => view.Tiles[p].Name));

            var requestedItems = new List<string>();
            if (acceptTrade.RequestedCash > 0) requestedItems.Add($"£{acceptTrade.RequestedCash}");
            if (acceptTrade.RequestedPositions is { Count: > 0 })
                requestedItems.AddRange(acceptTrade.RequestedPositions.Select(p => view.Tiles[p].Name));

            var rejectedOfferSuffix = isRevisedIncoming && _rejectedIncomingOffers.Count > 0
                ? $" (rejected: {string.Join(", ", _rejectedIncomingOffers)})"
                : "";
            var rejectedSuffix = isRevisedIncoming && _rejectedIncomingRequests.Count > 0
                ? $" (rejected: {string.Join(", ", _rejectedIncomingRequests)})"
                : "";

            Console.WriteLine($"\n=== Trade Offer from {fromName} ===");
            Console.WriteLine($"  They offer:   {(offeredItems.Count > 0 ? string.Join(", ", offeredItems) : "nothing")}{rejectedOfferSuffix}");
            Console.WriteLine($"  They request: {(requestedItems.Count > 0 ? string.Join(", ", requestedItems) : "nothing")}{rejectedSuffix}");
        }
        else
        {
            _lastIncomingKey = null;
            _rejectedIncomingRequests.Clear();
            _rejectedIncomingOffers.Clear();
            _lastIncomingRequestedCash = 0;
            _lastIncomingOfferedCash = 0;
        }

        Console.WriteLine($"\n>>> Your turn, {Name} ({Token}) — £{me.Cash} <<<");
                Console.WriteLine("  [1] Continue / Roll dice");
                var nextIdx = 2;
                for (var i = 0; i < groups.Count; i++)
                {
                    Console.WriteLine($"  [{nextIdx++}] {groups[i].Label} ({groups[i].Actions.Count})");
                }

                int? tradeOptionIdx = null;
                if (canTrade)
                {
                    tradeOptionIdx = nextIdx;
                    Console.WriteLine($"  [{nextIdx++}] Propose trade");
                }

                var choice = ReadChoice(1, nextIdx - 1);
                if (choice == 1)
                {
                    return endMgmt;
                }

                if (tradeOptionIdx is int tIdx && choice == tIdx)
                {
                    var proposal = BuildTradeProposal(me, tradeTargets, view);
                    if (proposal is not null)
                    {
                        return proposal;
                    }
                    continue;
                }

                selectedGroup = groups[choice - 2];
                _activeSubmenu = selectedGroup.Label;
            }

            if (_lastSubmenuLines > 0 && !Console.IsInputRedirected)
            {
                Console.Write($"\x1b[{_lastSubmenuLines}A\r\x1b[J");
            }
            Console.WriteLine($"\n--- {selectedGroup.Label} (£{me.Cash}) ---");
            Console.WriteLine("  [0] Back");
            for (var i = 0; i < selectedGroup.Actions.Count; i++)
            {
                Console.WriteLine($"  [{i + 1}] {Describe(selectedGroup.Actions[i], view)}");
            }
            _lastSubmenuLines = selectedGroup.Actions.Count + 4;

            var subChoice = ReadChoice(0, selectedGroup.Actions.Count);
            if (subChoice == 0)
            {
                _activeSubmenu = null;
                _lastSubmenuLines = 0;
                continue;
            }

            return selectedGroup.Actions[subChoice - 1];
        }
    }

    private GameAction.ProposeTrade? BuildTradeProposal(
        AccountSnapshot me,
        List<AccountSnapshot> targets,
        GameView view)
    {
        targets = targets.Where(p => p.Type == AccountType.Player).ToList();
        AccountSnapshot? target = null;
        var offeredProps = new List<int>();
        var requestedProps = new List<int>();
        var offeredCash = 0;
        var requestedCash = 0;
        var step = 0;
        var stepLines = new Stack<int>();

        // Offer to refine the previous trade proposal (e.g. after a rejection)
        if (_lastTrade is not null && targets.FirstOrDefault(t => t.Id == _lastTrade.TargetPlayerId) is AccountSnapshot prevTarget)
        {
            Console.WriteLine("\n--- Refine previous trade? ---");
            Console.WriteLine($"  To {prevTarget.Name}: offer {FormatItems(_lastTrade.OfferedCash, _lastTrade.OfferedPositions.ToList(), view)} for {FormatItems(_lastTrade.RequestedCash, _lastTrade.RequestedPositions.ToList(), view)}");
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
                offeredProps = _lastTrade.OfferedPositions.Where(p => me.OwnedPositions.Contains(p)).ToList();
                requestedProps = _lastTrade.RequestedPositions.Where(p => prevTarget.OwnedPositions.Contains(p)).ToList();
                offeredCash = Math.Clamp(_lastTrade.OfferedCash, 0, me.Cash);
                requestedCash = Math.Clamp(_lastTrade.RequestedCash, 0, prevTarget.Cash);
                step = 3; // jump straight to Cash to offer
            }
        }

        while (true)
        {
            switch (step)
            {
                case 0:
                {
                    Console.WriteLine("\n--- Propose Trade (Esc to cancel) ---");
                    Console.WriteLine("  [0] Cancel");
                    var byNumber = new Dictionary<int, AccountSnapshot>();
                    var allPlayers = view.Players.ToList();
                    foreach (var t in targets)
                    {
                        var seatNumber = allPlayers.FindIndex(p => p.Id == t.Id) + 1;
                        byNumber[seatNumber] = t;
                        Console.WriteLine($"  [{seatNumber}] {t.Name} (£{t.Cash}, {t.OwnedPositions.Count} props)");
                    }

                    var allowedKeys = string.Join(", ", byNumber.Keys.OrderBy(k => k));
                    target = null;
                    while (target is null)
                    {
                        Console.Write($"Choose (0/Esc to cancel, or {allowedKeys}): ");
                        var input = ReadLineOrEscape();
                        if (input is null || input.Trim() == "0")
                        {
                            Console.WriteLine("Trade cancelled.");
                            return null;
                        }
                        if (int.TryParse(input.Trim(), out var num))
                        {
                            byNumber.TryGetValue(num, out target);
                        }
                        if (target is null)
                        {
                            Console.WriteLine($"Please enter 0, Esc, or one of: {allowedKeys}.");
                        }
                    }
                    stepLines.Push(byNumber.Count + 5);
                    step = 1;
                    break;
                }

                case 1:
                {
                    var myTradeable = me.OwnedPositions.Where(pos => view.GetProperty(pos).Houses == 0).OrderBy(p => p).ToList();
                    var picked = PickProperties("Your property to offer", myTradeable, view, offeredProps);
                    if (picked is null)
                    {
                        if (stepLines.TryPop(out var prev) && !Console.IsInputRedirected)
                            Console.Write($"\x1b[{prev}A\r\x1b[J");
                        step = 0;
                        break;
                    }
                    offeredProps = picked;
                    step = 2;
                    break;
                }

                case 2:
                {
                    var theirTradeable = target!.OwnedPositions.Where(pos => view.GetProperty(pos).Houses == 0).OrderBy(p => p).ToList();
                    var picked = PickProperties($"{target.Name}'s property to request", theirTradeable, view, requestedProps);
                    if (picked is null)
                    {
                        if (offeredProps.Count > 0 || me.OwnedPositions.Any(pos => view.GetProperty(pos).Houses == 0))
                            Console.Write("\x1b[3A\r\x1b[J");
                        step = 1;
                        break;
                    }
                    requestedProps = picked;
                    step = 3;
                    break;
                }

                case 3:
                {
                    Console.Write($"Cash to offer (0-{me.Cash}, Enter={offeredCash}, Esc=back): ");
                    var ocInput = ReadLineOrEscape();
                    if (ocInput is null)
                    {
                        Console.Write("\x1b[3A\r\x1b[J");
                        step = 2;
                        break;
                    }
                    ocInput = ocInput.Trim();
                    if (ocInput.Equals("c", StringComparison.OrdinalIgnoreCase))
                    {
                        step = 2;
                        break;
                    }
                    if (!string.IsNullOrEmpty(ocInput) && int.TryParse(ocInput, out var oc))
                        offeredCash = Math.Clamp(oc, 0, me.Cash);
                    step = 4;
                    break;
                }

                case 4:
                {
                    Console.Write($"Cash to request (0-{target!.Cash}, Enter={requestedCash}, Esc=back): ");
                    var rcInput = ReadLineOrEscape();
                    if (rcInput is null)
                    {
                        if (!Console.IsInputRedirected)
                            Console.Write("\x1b[2A\r\x1b[J");
                        step = 3;
                        break;
                    }
                    rcInput = rcInput.Trim();
                    if (rcInput.Equals("c", StringComparison.OrdinalIgnoreCase))
                    {
                        step = 3;
                        break;
                    }
                    if (!string.IsNullOrEmpty(rcInput) && int.TryParse(rcInput, out var rc))
                        requestedCash = Math.Clamp(rc, 0, target.Cash);

                    var hasOffer = offeredCash > 0 || offeredProps.Count > 0;
                    var hasRequest = requestedCash > 0 || requestedProps.Count > 0;
                    if (!hasOffer || !hasRequest)
                    {
                        Console.WriteLine("Both sides must offer something. Press Esc to adjust.");
                        step = 3;
                        break;
                    }
                    step = 5;
                    break;
                }

                case 5:
                {
                    Console.WriteLine("\nConfirm trade proposal:");
                    Console.WriteLine($"  You offer:   {FormatItems(offeredCash, offeredProps, view)}");
                    Console.WriteLine($"  You request: {FormatItems(requestedCash, requestedProps, view)}");
                    Console.Write("  [1] Send trade  [0/Esc] Back: ");
                    var confirm = ReadLineOrEscape();
                    if (confirm is null || confirm.Trim() == "0")
                    {
                        step = 4;
                        break;
                    }
                    if (confirm.Trim() == "1")
                    {
                        var proposal = new GameAction.ProposeTrade(target!.Id, offeredCash, requestedCash, offeredProps, requestedProps);
                        _lastTrade = proposal;
                        return proposal;
                    }
                    Console.WriteLine("Please enter 1 to send, or 0/Esc to go back.");
                    break;
                }
            }
        }
    }

    private static string FormatItems(int cash, List<int> positions, GameView view)
    {
        var items = new List<string>();
        if (cash > 0) items.Add($"£{cash}");
        items.AddRange(positions.Select(p => view.Tiles[p].Name));
        return items.Count > 0 ? string.Join(", ", items) : "nothing";
    }

    private static List<int>? PickProperties(string prompt, List<int> positions, GameView view, List<int>? preselected = null)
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
        Console.WriteLine($"{prompt} (↑/↓ move, Space toggle, Enter confirm, Esc cancel):");
        var firstRender = true;

        void RenderList()
        {
            if (!firstRender)
                Console.Write($"\x1b[{positions.Count}A\r");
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
                    Console.Write($"\x1b[{positions.Count}A\r\x1b[J");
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
                    Console.Write($"\x1b[{positions.Count + 1}A\r\x1b[J");
                    return null;
            }
        }
    }

    private static List<GameAction>? PickLiquidationActions(
        AccountSnapshot me,
        List<GameAction> options,
        GameView view)
    {
        var cursor = 0;
        var selected = new bool[options.Count];
        Console.WriteLine($"\n>>> Raise funds, {me.Name} (£{me.Cash}) — ↑/↓ move, Space toggle, Enter apply selected, Esc for single menu <<<");
        var firstRender = true;

        static int Proceeds(GameAction action, GameView v) => action switch
        {
            GameAction.SellHouse s => v.Tiles[s.Position].HouseCost / 2,
            GameAction.MortgageProperty m => v.Tiles[m.Position].MortgageValue,
            _ => 0
        };

        void Render()
        {
            if (!firstRender)
                Console.Write($"\x1b[{options.Count + 1}A\r");
            firstRender = false;
            var total = 0;
            for (var i = 0; i < options.Count; i++)
            {
                if (selected[i]) total += Proceeds(options[i], view);
                var pointer = i == cursor ? ">" : " ";
                var box = selected[i] ? "[x]" : "[ ]";
                var line = $"  {pointer} {box} {Describe(options[i], view)}";
                Console.WriteLine(line.PadRight(Math.Max(line.Length, 60)));
            }
            var footer = $"  Selected proceeds: +£{total} (new cash: £{me.Cash + total})";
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
                case ConsoleKey.Spacebar:
                    selected[cursor] = !selected[cursor];
                    Render();
                    break;
                case ConsoleKey.Enter:
                    var chosen = new List<GameAction>();
                    for (var i = 0; i < options.Count; i++)
                    {
                        if (selected[i]) chosen.Add(options[i]);
                    }
                    return chosen;
                case ConsoleKey.Escape:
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

    private static int ReadChoice(int min, int max)
    {
        while (true)
        {
            Console.Write($"Choose ({min}-{max}): ");
            var input = Console.ReadLine()?.Trim();
            if (int.TryParse(input, out var choice) && choice >= min && choice <= max)
            {
                return choice;
            }

            Console.WriteLine($"Please enter a number between {min} and {max}.");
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
