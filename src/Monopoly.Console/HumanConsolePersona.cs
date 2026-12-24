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
                Console.WriteLine($"\n>>> Your turn, {Name} ({Token}) — £{me.Cash} <<<");
                Console.WriteLine("  [1] Continue / Roll dice");
                for (var i = 0; i < groups.Count; i++)
                {
                    Console.WriteLine($"  [{i + 2}] {groups[i].Label} ({groups[i].Actions.Count})");
                }

                var choice = ReadChoice(1, groups.Count + 1);
                if (choice == 1)
                {
                    return endMgmt;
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
