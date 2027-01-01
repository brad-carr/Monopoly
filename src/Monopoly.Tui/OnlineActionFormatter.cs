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
}
