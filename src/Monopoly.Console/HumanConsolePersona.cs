using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;

namespace Monopoly.ConsoleApp;

public sealed class HumanConsolePersona(string name, string token) : IPlayerPersona
{
    private string? _activeSubmenu;

    public string Name { get; } = name;
    public string Token { get; } = token;

    public Task<GameAction> ChooseActionAsync(
        GameView view,
        IReadOnlyList<GameAction> validActions,
        CancellationToken ct = default)
    {
        if (validActions.Count == 1)
        {
            return Task.FromResult(validActions[0]);
        }

        var me = view.GetPlayer(view.CurrentPlayerId);
        var endMgmt = validActions.OfType<GameAction.EndTurnManagement>().FirstOrDefault();
        if (endMgmt is not null)
        {
            return Task.FromResult(ChooseManagementAction(me, view, validActions, endMgmt));
        }

        var acceptTrade = validActions.OfType<GameAction.AcceptTrade>().FirstOrDefault();
        if (acceptTrade is not null && acceptTrade.FromPlayerId is PlayerId fromId)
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
        PlayerSnapshot me,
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
        if (acceptTrade is not null && acceptTrade.FromPlayerId is PlayerId fromId)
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
        PlayerSnapshot me,
        List<PlayerSnapshot> targets,
        GameView view)
    {
        Console.WriteLine("\n--- Propose Trade ---");
        Console.WriteLine("  [0] Cancel");
        var byNumber = new Dictionary<int, PlayerSnapshot>();
        var allPlayers = view.Players.ToList();
        foreach (var t in targets)
        {
            var seatNumber = allPlayers.FindIndex(p => p.Id == t.Id) + 1;
            byNumber[seatNumber] = t;
            Console.WriteLine($"  [{seatNumber}] {t.Name} (£{t.Cash}, {t.OwnedPositions.Count} props)");
        }

        var allowedKeys = string.Join(", ", byNumber.Keys.OrderBy(k => k));
        PlayerSnapshot? target = null;
        while (target is null)
        {
            Console.Write($"Choose (0 to cancel, or {allowedKeys}): ");
            var input = Console.ReadLine()?.Trim();
            if (int.TryParse(input, out var num))
            {
                if (num == 0)
                {
                    return null;
                }
                byNumber.TryGetValue(num, out target);
            }
            if (target is null)
            {
                Console.WriteLine($"Please enter 0 or one of: {allowedKeys}.");
            }
        }
        var myTradeable = me.OwnedPositions.Where(pos => view.GetProperty(pos).Houses == 0).OrderBy(p => p).ToList();
        var theirTradeable = target.OwnedPositions.Where(pos => view.GetProperty(pos).Houses == 0).OrderBy(p => p).ToList();

        var offeredProps = PickProperties("Your property to offer", myTradeable, view);
        var requestedProps = PickProperties($"{target.Name}'s property to request", theirTradeable, view);

        Console.Write($"Cash to offer (0-{me.Cash}): ");
        var offeredCash = int.TryParse(Console.ReadLine()?.Trim(), out var oc) ? Math.Clamp(oc, 0, me.Cash) : 0;

        Console.Write($"Cash to request (0-{target.Cash}): ");
        var requestedCash = int.TryParse(Console.ReadLine()?.Trim(), out var rc) ? Math.Clamp(rc, 0, target.Cash) : 0;

        if (offeredProps.Count == 0 && requestedProps.Count == 0 && offeredCash == 0 && requestedCash == 0)
        {
            Console.WriteLine("Trade cancelled (empty proposal).");
            return null;
        }

        return new GameAction.ProposeTrade(target.Id, offeredCash, requestedCash, offeredProps, requestedProps);
    }

    private static List<int> PickProperties(string prompt, List<int> positions, GameView view)
    {
        var chosen = new List<int>();
        if (positions.Count == 0)
        {
            return chosen;
        }

        Console.WriteLine($"\n{prompt} (comma-separated numbers, or Enter for none):");
        for (var i = 0; i < positions.Count; i++)
        {
            var tile = view.Tiles[positions[i]];
            Console.WriteLine($"  [{i + 1}] {tile.Name} (£{tile.Price})");
        }

        var input = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(input))
        {
            return chosen;
        }

        foreach (var part in input.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(part, out var idx) && idx >= 1 && idx <= positions.Count)
            {
                var pos = positions[idx - 1];
                if (!chosen.Contains(pos))
                {
                    chosen.Add(pos);
                }
            }
        }

        return chosen;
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
