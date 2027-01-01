using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;

namespace Monopoly.Tui;

/// <summary>
/// Formats server-sent online action descriptors into concise labels for the TUI prompt.
/// </summary>
public static class OnlineActionFormatter
{
    public static string Format(
        string kind,
        int? position,
        int? amount,
        IReadOnlyList<Tile> tiles,
        string currencySymbol)
    {
        var tile = position.HasValue && position.Value >= 0 && position.Value < tiles.Count
            ? tiles[position.Value]
            : null;
        var tileName = tile?.Name;

        return kind switch
        {
            "BuyProperty" when tile is not null => $"Buy {tile.Name} ({currencySymbol}{tile.Price})",
            "DeclineProperty" when tileName is not null => $"Decline {tileName}",
            "BuildHouse" when tileName is not null => $"Build house on {tileName}",
            "SellHouse" when tileName is not null => $"Sell house on {tileName}",
            "MortgageProperty" when tileName is not null => $"Mortgage {tileName}",
            "UnmortgageProperty" when tileName is not null => $"Unmortgage {tileName}",
            "PlaceBid" when amount.HasValue => $"Bid {currencySymbol}{amount.Value}",
            "PassAuction" => "Pass auction",
            "PayJailFine" => $"Pay jail fine ({currencySymbol}50)",
            "UseGetOutOfJailFreeCard" => "Use Get Out of Jail Free card",
            "RollForJailDouble" => "Roll for double",
            "EndTurn" => "End turn",
            _ => tileName is not null ? $"{kind} ({tileName})" : kind,
        };
    }

    public static GameAction ParseAction(
        string kind,
        int? position,
        int? amount,
        AccountId? fromPlayerId = null,
        int offeredCash = 0,
        int requestedCash = 0,
        IReadOnlyList<int>? offeredPositions = null,
        IReadOnlyList<int>? requestedPositions = null) =>
        kind switch
        {
            "BuyProperty" => new GameAction.BuyProperty(position ?? 0),
            "DeclineProperty" => new GameAction.DeclineProperty(position ?? 0),
            "BuildHouse" => new GameAction.BuildHouse(position ?? 0),
            "SellHouse" => new GameAction.SellHouse(position ?? 0),
            "MortgageProperty" => new GameAction.MortgageProperty(position ?? 0),
            "UnmortgageProperty" => new GameAction.UnmortgageProperty(position ?? 0),
            "PlaceBid" => new GameAction.PlaceBid(position ?? 0, amount ?? 0),
            "PassAuction" => new GameAction.PassAuction(position ?? 0),
            "PayJailFine" => new GameAction.PayJailFine(),
            "UseGetOutOfJailFreeCard" => new GameAction.UseGetOutOfJailFreeCard(),
            "RollForJailDouble" => new GameAction.RollForJailDouble(),
            "PayIncomeTaxFlat" => new GameAction.PayIncomeTaxFlat(amount ?? 200),
            "PayIncomeTaxPercent" => new GameAction.PayIncomeTaxPercent(amount ?? 200),
            "AcceptTrade" => new GameAction.AcceptTrade(fromPlayerId, offeredCash, requestedCash, offeredPositions, requestedPositions),
            "RejectTrade" => new GameAction.RejectTrade(fromPlayerId, offeredCash, requestedCash, offeredPositions, requestedPositions),
            _ => new GameAction.EndTurnManagement(),
        };
}
