using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;

namespace Monopoly.ConsoleApp;

public sealed class BoardConsoleRenderer : IGameRenderer
{
    private const int CellWidth = 9;
    private const int GridSize = 11;
    private const int MaxLogLines = 8;

    private readonly Queue<string> _log = new();
    private readonly List<string> _history = [];
    private readonly int _delayMs;

    private static readonly string[] PlayerColors =
    [
        "\x1b[96m", // Player 1: Bright Cyan
        "\x1b[93m", // Player 2: Bright Yellow
        "\x1b[95m", // Player 3: Bright Magenta
        "\x1b[92m", // Player 4: Bright Green
        "\x1b[91m", // Player 5: Bright Red
        "\x1b[94m", // Player 6: Bright Blue
    ];

    public BoardConsoleRenderer(int delayMs = 0)
    {
        _delayMs = delayMs;
    }

    public async Task OnEventAsync(GameEvent gameEvent, GameView view, CancellationToken ct = default)
    {
        var message = FormatEvent(gameEvent, view);
        if (message is not null)
        {
            _history.Add($"[T{view.TurnNumber,3}] {message}");
            _log.Enqueue(message);
            while (_log.Count > MaxLogLines)
            {
                _log.Dequeue();
            }
        }

        if (gameEvent is GameEvent.GameStarted or GameEvent.PlayerMoved or GameEvent.PropertyPurchased
            or GameEvent.RentPaid or GameEvent.TaxPaid or GameEvent.SentToJail or GameEvent.PlayerBankrupt
            or GameEvent.GameEnded)
        {
            Render(view);
            if (_delayMs > 0)
            {
                await Task.Delay(_delayMs, ct);
            }
        }

        if (gameEvent is GameEvent.GameEnded)
        {
            Console.WriteLine("\n=== Move History ===");
            foreach (var line in _history)
            {
                Console.WriteLine(line);
            }
        }
    }

    private void Render(GameView view)
    {
        var playersByPos = view.Players
            .Where(p => !p.IsBankrupt)
            .GroupBy(p => p.Position)
            .ToDictionary(g => g.Key, g => g.ToList());

        var sb = new System.Text.StringBuilder();

        // Top row: positions 20..30 (Free Parking -> Go To Jail)
        sb.AppendLine(HorizontalBorder('┌', '┬', '┐'));
        sb.AppendLine(RenderRow(Enumerable.Range(20, 11).ToArray(), view, playersByPos));
        sb.AppendLine(RenderOwnerRow(Enumerable.Range(20, 11).ToArray(), view));
        sb.AppendLine(InnerBorder('├', '┴', '┤', GridSize));

        // Middle rows: left col 19..11, right col 31..39
        var centerLines = BuildCenterLines(view);
        for (var row = 0; row < 9; row++)
        {
            var leftPos = 19 - row;
            var rightPos = 31 + row;
            var centerWidth = (CellWidth * 9) + 8;

            var line1 = centerRowText(row * 2, centerLines, centerWidth);
            var line2 = centerRowText(row * 2 + 1, centerLines, centerWidth);

            sb.AppendLine($"│{FormatTileCell(view.Tiles[leftPos], leftPos, playersByPos)}│{line1}│{FormatTileCell(view.Tiles[rightPos], rightPos, playersByPos)}│");
            sb.AppendLine($"│{FormatOwnerCell(leftPos, view)}│{line2}│{FormatOwnerCell(rightPos, view)}│");

            if (row < 8)
            {
                sb.AppendLine($"├{new string('─', CellWidth)}┤{new string(' ', centerWidth)}├{new string('─', CellWidth)}┤");
            }
        }

        // Bottom row: positions 10..0 (Jail -> Go)
        sb.AppendLine(InnerBorder('├', '┬', '┤', GridSize));
        sb.AppendLine(RenderRow(Enumerable.Range(0, 11).Reverse().ToArray(), view, playersByPos));
        sb.AppendLine(RenderOwnerRow(Enumerable.Range(0, 11).Reverse().ToArray(), view));
        sb.AppendLine(HorizontalBorder('└', '┴', '┘'));

        Console.WriteLine(sb.ToString());
    }

    private string centerRowText(int index, List<string> lines, int width)
    {
        if (index >= lines.Count)
        {
            return new string(' ', width);
        }

        var text = lines[index];
        var pad = Math.Max(0, width - text.Length);
        return $" {text}{new string(' ', Math.Max(0, pad - 1))}";
    }

    private List<string> BuildCenterLines(GameView view)
    {
        var lines = new List<string>
        {
            $"MONOPOLY (UK Edition)  —  Turn {view.TurnNumber}",
            new string('─', 46),
        };

        for (var i = 0; i < view.Players.Count; i++)
        {
            var p = view.Players[i];
            var marker = PlayerMarker(i);
            var status = p.IsBankrupt ? "BANKRUPT" : p.InJail ? $"IN JAIL (t{p.JailTurns})" : $"pos {p.Position,2}";
            var current = p.Id == view.CurrentPlayerId && !p.IsBankrupt ? "◄" : " ";
            lines.Add($"[{marker}] {p.Name,-10} £{p.Cash,5}  props:{p.OwnedPositions.Count,2}  {status} {current}");
        }

        lines.Add("");
        lines.Add("Recent events:");
        foreach (var entry in _log)
        {
            lines.Add($"  • {(entry.Length > 78 ? entry[..75] + "..." : entry)}");
        }

        return lines;
    }

    private static string HorizontalBorder(char left, char mid, char right) =>
        $"{left}{string.Join(mid, Enumerable.Repeat(new string('─', CellWidth), GridSize))}{right}";

    private static string InnerBorder(char left, char mid, char right, int cols) =>
        $"{left}{new string('─', CellWidth)}┼{string.Join(mid, Enumerable.Repeat(new string('─', CellWidth), cols - 2))}┼{new string('─', CellWidth)}{right}";

    private static string RenderRow(int[] positions, GameView view, Dictionary<int, List<PlayerSnapshot>> playersByPos) =>
        $"│{string.Join('│', positions.Select(pos => FormatTileCell(view.Tiles[pos], pos, playersByPos)))}│";

    private static string RenderOwnerRow(int[] positions, GameView view) =>
        $"│{string.Join('│', positions.Select(pos => FormatOwnerCell(pos, view)))}│";

    private static string FormatTileCell(Tile tile, int pos, Dictionary<int, List<PlayerSnapshot>> playersByPos)
    {
        var label = ShortName(tile);
        var color = AnsiColor(tile.ColorGroup);
        var reset = color.Length > 0 ? "\x1b[0m" : "";
        var padded = label.Length > CellWidth ? label[..CellWidth] : label.PadRight(CellWidth);
        return $"{color}{padded}{reset}";
    }

    private static string PlayerMarker(int index) => (index + 1).ToString();

    private static string PlayerColor(int index) => PlayerColors[index % PlayerColors.Length];

    private static string FormatOwnerCell(int pos, GameView view)
    {
        var tokenChars = new List<string>();
        var rawTokenLen = 0;
        for (var i = 0; i < view.Players.Count; i++)
        {
            var p = view.Players[i];
            if (!p.IsBankrupt && p.Position == pos)
            {
                var m = PlayerMarker(i);
                tokenChars.Add($"{PlayerColor(i)}{m}\x1b[0m");
                rawTokenLen += m.Length;
            }
        }

        var ownerId = view.Properties.FirstOrDefault(p => p.Position == pos)?.OwnerId;
        var ownerTag = " ";
        if (ownerId is not null)
        {
            var ownerIdx = view.Players.ToList().FindIndex(p => p.Id == ownerId.Value);
            if (ownerIdx >= 0)
            {
                ownerTag = $"{PlayerColor(ownerIdx)}{PlayerMarker(ownerIdx)}\x1b[0m";
            }
        }

        var rawLen = 1 + 1 + (tokenChars.Count > 0 ? rawTokenLen + 2 : 0);
        var tokenStr = tokenChars.Count > 0 ? $"[{string.Concat(tokenChars)}]" : "";
        var pad = Math.Max(0, CellWidth - rawLen);
        return $"{ownerTag} {tokenStr}{new string(' ', pad)}";
    }

    private static string ShortName(Tile tile) => tile.Id switch
    {
        "go" => "GO +£200",
        "old_kent_road" => "Old Kent",
        "whitechapel_road" => "Whitechpl",
        "income_tax" => "Inc Tax",
        "kings_cross_station" => "Kings X",
        "the_angel_islington" => "Angel Isl",
        "euston_road" => "Euston Rd",
        "pentonville_road" => "Pentnvl",
        "jail" => "JAIL/Vis",
        "pall_mall" => "Pall Mall",
        "electric_company" => "Electric",
        "whitehall" => "Whitehall",
        "northumberland_avenue" => "Northmbr",
        "marylebone_station" => "Marylebne",
        "bow_street" => "Bow St",
        "marlborough_street" => "Marlboro",
        "vine_street" => "Vine St",
        "free_parking" => "FREE PRK",
        "strand" => "Strand",
        "fleet_street" => "Fleet St",
        "trafalgar_square" => "Trafalgar",
        "fenchurch_street_station" => "Fenchurch",
        "leicester_square" => "Leicester",
        "coventry_street" => "Coventry",
        "water_works" => "Water Wk",
        "piccadilly" => "Piccadlly",
        "go_to_jail" => "GO JAIL!",
        "regent_street" => "Regent St",
        "oxford_street" => "Oxford St",
        "bond_street" => "Bond St",
        "liverpool_street_station" => "Lpool St",
        "park_lane" => "Park Lane",
        "super_tax" => "Super Tax",
        "mayfair" => "Mayfair",
        _ when tile.Type == TileType.Chance => "Chance ?",
        _ when tile.Type == TileType.CommunityChest => "Chest",
        _ => tile.Name[..Math.Min(CellWidth, tile.Name.Length)]
    };

    private static string AnsiColor(ColorGroup group) => group switch
    {
        ColorGroup.Brown => "\x1b[38;5;130m",
        ColorGroup.LightBlue => "\x1b[96m",
        ColorGroup.Pink => "\x1b[95m",
        ColorGroup.Orange => "\x1b[38;5;208m",
        ColorGroup.Red => "\x1b[91m",
        ColorGroup.Yellow => "\x1b[93m",
        ColorGroup.Green => "\x1b[92m",
        ColorGroup.DarkBlue => "\x1b[94m",
        _ => ""
    };

    private static string? FormatEvent(GameEvent gameEvent, GameView view)
    {
        string Name(PlayerId id) => view.GetPlayer(id).Name;
        return gameEvent switch
        {
            GameEvent.GameStarted e => $"Started: {string.Join(", ", e.Players.Select(p => p.Name))}",
            GameEvent.DiceRolled e => $"{Name(e.PlayerId)} rolled {e.Die1}+{e.Die2}{(e.IsDouble ? " (double)" : "")}",
            GameEvent.PlayerMoved e => $"{Name(e.PlayerId)} -> {view.Tiles[e.ToPosition].Name}{(e.PassedGo ? " (+£200)" : "")}",
            GameEvent.PropertyPurchased e => $"{Name(e.PlayerId)} bought {e.TileName} (£{e.Price})",
            GameEvent.PropertyDeclined e => $"{Name(e.PlayerId)} declined {e.TileName}",
            GameEvent.RentPaid e => $"{Name(e.FromPlayerId)} paid £{e.Amount} rent to {Name(e.ToPlayerId)}",
            GameEvent.TaxPaid e => $"{Name(e.PlayerId)} paid £{e.Amount} ({e.TileName})",
            GameEvent.CardDrawn e => $"{Name(e.PlayerId)} {e.Deck}: {e.Text}",
            GameEvent.SentToJail e => $"{Name(e.PlayerId)} sent to Jail!",
            GameEvent.ReleasedFromJail e => $"{Name(e.PlayerId)} left Jail ({e.Reason})",
            GameEvent.HouseBuilt e => $"{Name(e.PlayerId)} built on {e.TileName} (lvl {e.NewHouseCount}, -£{e.Cost})",
            GameEvent.HouseSold e => $"{Name(e.PlayerId)} sold house on {e.TileName} (lvl {e.NewHouseCount}, +£{e.Refund})",
            GameEvent.PropertyMortgaged e => $"{Name(e.PlayerId)} mortgaged {e.TileName} (+£{e.AmountReceived})",
            GameEvent.PropertyUnmortgaged e => $"{Name(e.PlayerId)} unmortgaged {e.TileName} (-£{e.Cost})",
            GameEvent.AuctionStarted e => $"Auction started for {e.TileName}",
            GameEvent.BidPlaced e => $"{Name(e.PlayerId)} bid £{e.Amount}",
            GameEvent.AuctionWon e => $"{Name(e.WinnerId)} won {e.TileName} auction for £{e.Amount}",
            GameEvent.AuctionNoSale e => $"No bids for {e.TileName}",
            GameEvent.FreeParkingCollected e => $"{Name(e.PlayerId)} collected £{e.Amount} from Free Parking!",
            GameEvent.TradeAccepted e => $"{Name(e.FromPlayerId)} traded with {Name(e.ToPlayerId)}",
            GameEvent.TradeRejected e => $"{Name(e.ToPlayerId)} rejected trade from {Name(e.FromPlayerId)}",
            GameEvent.PlayerBankrupt e => $"{Name(e.PlayerId)} went BANKRUPT!",
            GameEvent.GameEnded e => $"Game over ({e.TotalTurns} turns). Winner: {Name(e.WinnerId)} (£{view.GetPlayer(e.WinnerId).Cash})",
            _ => null
        };
    }
}
