using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;

namespace Monopoly.ConsoleApp;

public sealed class HumanConsolePersona(string name, string token) : IPlayerPersona
{
    private string? _activeSubmenu;
    private readonly Queue<GameAction> _pendingActions = [];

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
        if (acceptTrade is not null && acceptTrade.FromPlayerId is AccountId fromId)
        {
            var fromName = view.GetPlayer(fromId).Name;
            var offeredItems = new List<string>();
            if (acceptTrade.OfferedCash > 0) offeredItems.Add($"£{acceptTrade.OfferedCash}");
            if (acceptTrade.OfferedPositions is { Count: > 0 })
                offeredItems.AddRange(acceptTrade.OfferedPositions.Select(p => view.Tiles[p].Name));

            var requestedItems = new List<string>();
            if (acceptTrade.RequestedCash > 0) requestedItems.Add($"£{acceptTrade.RequestedCash}");
            if (acceptTrade.RequestedPositions is { Count: > 0 })
                requestedItems.AddRange(acceptTrade.RequestedPositions.Select(p => view.Tiles[p].Name));

            Console.WriteLine($"\n=== Trade Offer from {fromName} ===");
            Console.WriteLine($"  They offer:   {(offeredItems.Count > 0 ? string.Join(", ", offeredItems) : "nothing")}");
            Console.WriteLine($"  They request: {(requestedItems.Count > 0 ? string.Join(", ", requestedItems) : "nothing")}");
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
        if (acceptTrade is not null && acceptTrade.FromPlayerId is AccountId fromId)
        {
            var fromName = view.GetPlayer(fromId).Name;
            var offeredItems = new List<string>();
            if (acceptTrade.OfferedCash > 0) offeredItems.Add($"£{acceptTrade.OfferedCash}");
            if (acceptTrade.OfferedPositions is { Count: > 0 })
                offeredItems.AddRange(acceptTrade.OfferedPositions.Select(p => view.Tiles[p].Name));

            var requestedItems = new List<string>();
            if (acceptTrade.RequestedCash > 0) requestedItems.Add($"£{acceptTrade.RequestedCash}");
            if (acceptTrade.RequestedPositions is { Count: > 0 })
                requestedItems.AddRange(acceptTrade.RequestedPositions.Select(p => view.Tiles[p].Name));

            Console.WriteLine($"\n=== Trade Offer from {fromName} ===");
            Console.WriteLine($"  They offer:   {(offeredItems.Count > 0 ? string.Join(", ", offeredItems) : "nothing")}");
            Console.WriteLine($"  They request: {(requestedItems.Count > 0 ? string.Join(", ", requestedItems) : "nothing")}");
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

            Console.WriteLine($"\n--- {selectedGroup.Label} (£{me.Cash}) ---");
            Console.WriteLine("  [0] Back");
            for (var i = 0; i < selectedGroup.Actions.Count; i++)
            {
                Console.WriteLine($"  [{i + 1}] {Describe(selectedGroup.Actions[i], view)}");
            }

            var subChoice = ReadChoice(0, selectedGroup.Actions.Count);
            if (subChoice == 0)
            {
                _activeSubmenu = null;
                continue;
            }

            return selectedGroup.Actions[subChoice - 1];
        }
    }

    private static GameAction.ProposeTrade? BuildTradeProposal(
        AccountSnapshot me,
        List<AccountSnapshot> targets,
        GameView view)
    {
        targets = targets.Where(p => p.Type == AccountType.Player).ToList();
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
        AccountSnapshot? target = null;
        while (target is null)
        {
            Console.Write($"Choose (0/Esc to cancel, or {allowedKeys}): ");
            var input = ReadLineOrEscape();
            if (input is null)
            {
                Console.WriteLine("Trade cancelled.");
                return null;
            }
            if (int.TryParse(input.Trim(), out var num))
            {
                if (num == 0)
                {
                    Console.WriteLine("Trade cancelled.");
                    return null;
                }
                byNumber.TryGetValue(num, out target);
            }
            if (target is null)
            {
                Console.WriteLine($"Please enter 0, Esc, or one of: {allowedKeys}.");
            }
        }

        var myTradeable = me.OwnedPositions.Where(pos => view.GetProperty(pos).Houses == 0).OrderBy(p => p).ToList();
        var theirTradeable = target.OwnedPositions.Where(pos => view.GetProperty(pos).Houses == 0).OrderBy(p => p).ToList();

        var offeredProps = PickProperties("Your property to offer", myTradeable, view);
        if (offeredProps is null)
        {
            Console.WriteLine("Trade cancelled.");
            return null;
        }

        var requestedProps = PickProperties($"{target.Name}'s property to request", theirTradeable, view);
        if (requestedProps is null)
        {
            Console.WriteLine("Trade cancelled.");
            return null;
        }

        Console.Write($"Cash to offer (0-{me.Cash}, or Esc to cancel): ");
        var ocInput = ReadLineOrEscape();
        if (ocInput is null || ocInput.Trim().Equals("c", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("Trade cancelled.");
            return null;
        }
        var offeredCash = int.TryParse(ocInput.Trim(), out var oc) ? Math.Clamp(oc, 0, me.Cash) : 0;

        Console.Write($"Cash to request (0-{target.Cash}, or Esc to cancel): ");
        var rcInput = ReadLineOrEscape();
        if (rcInput is null || rcInput.Trim().Equals("c", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("Trade cancelled.");
            return null;
        }
        var requestedCash = int.TryParse(rcInput.Trim(), out var rc) ? Math.Clamp(rc, 0, target.Cash) : 0;

        var hasOffer = offeredCash > 0 || offeredProps.Count > 0;
        var hasRequest = requestedCash > 0 || requestedProps.Count > 0;
        if (!hasOffer || !hasRequest)
        {
            Console.WriteLine("Trade cancelled (both sides must offer something).");
            return null;
        }

        Console.WriteLine("\nConfirm trade proposal:");
        Console.WriteLine($"  You offer:   {FormatItems(offeredCash, offeredProps, view)}");
        Console.WriteLine($"  You request: {FormatItems(requestedCash, requestedProps, view)}");
        Console.Write("  [1] Send trade  [0/Esc] Cancel: ");
        var confirm = ReadLineOrEscape();
        if (confirm is null || confirm.Trim() != "1")
        {
            Console.WriteLine("Trade cancelled.");
            return null;
        }

        return new GameAction.ProposeTrade(target.Id, offeredCash, requestedCash, offeredProps, requestedProps);
    }

    private static string FormatItems(int cash, List<int> positions, GameView view)
    {
        var items = new List<string>();
        if (cash > 0) items.Add($"£{cash}");
        items.AddRange(positions.Select(p => view.Tiles[p].Name));
        return items.Count > 0 ? string.Join(", ", items) : "nothing";
    }

    private static List<int>? PickProperties(string prompt, List<int> positions, GameView view)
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
        var selected = new bool[positions.Count];
        Console.WriteLine($"\n{prompt} (↑/↓ move, Space toggle, Enter confirm, Esc cancel):");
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
                    for (var i = 0; i < positions.Count; i++)
                    {
                        if (selected[i])
                            chosen.Add(positions[i]);
                    }
                    return chosen;
                case ConsoleKey.Escape:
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
