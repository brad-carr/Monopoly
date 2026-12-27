using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;

namespace Monopoly.ConsoleApp;

public sealed class BoardConsoleRenderer : IGameRenderer
{
    private const int CellWidth = 10;
    private const int GridSize = 11;
    private const int MaxLogLines = 8;

    private readonly Queue<string> _log = new();
    private readonly List<string> _history = [];
    private readonly int _delayMs;
    private readonly string _logFilePath;
    private readonly string _jsonlFilePath;
    private bool _hasRenderedOnce;
    private (int Die1, int Die2, bool IsDouble, string PlayerName)? _lastRoll;

    private static readonly string[] PlayerColors =
    [
        "\x1b[96m", // Player 1: Bright Cyan
        "\x1b[93m", // Player 2: Bright Yellow
        "\x1b[95m", // Player 3: Bright Magenta
        "\x1b[92m", // Player 4: Bright Green
        "\x1b[91m", // Player 5: Bright Red
        "\x1b[94m", // Player 6: Bright Blue
    ];

    public BoardConsoleRenderer(int delayMs = 0, string? logFilePath = null)
    {
        _delayMs = delayMs;
        var dir = Path.Combine(Directory.GetCurrentDirectory(), "data", "training");
        Directory.CreateDirectory(dir);
        _logFilePath = logFilePath ?? Path.Combine(dir, "last_game.log");
        _jsonlFilePath = Path.ChangeExtension(_logFilePath, ".jsonl");
    }

    public async Task OnEventAsync(GameEvent gameEvent, GameView view, CancellationToken ct = default)
    {
        if (gameEvent is GameEvent.GameStarted)
        {
            await File.WriteAllTextAsync(_logFilePath, string.Empty, ct);
            await File.WriteAllTextAsync(_jsonlFilePath, string.Empty, ct);
        }

        await File.AppendAllTextAsync(
            _jsonlFilePath,
            Monopoly.Core.Data.GameEventLog.SerializeEvent(view.TurnNumber, gameEvent) + Environment.NewLine,
            ct);

        var message = FormatEvent(gameEvent, view);
        if (message is not null)
        {
            var entry = $"[T{view.TurnNumber,3}] {message}";
            _history.Add(entry);
            await File.AppendAllTextAsync(_logFilePath, entry + Environment.NewLine, ct);
            _log.Enqueue(message);
            while (_log.Count > MaxLogLines)
            {
                _log.Dequeue();
            }
        }

        if (gameEvent is GameEvent.DiceRolled rolled)
        {
            _lastRoll = (rolled.Die1, rolled.Die2, rolled.IsDouble, view.GetPlayer(rolled.AccountId).Name);
        }

        if (gameEvent is GameEvent.TradeAccepted accepted)
        {
            Console.WriteLine($"\x1b[92m  ✓ Trade accepted between {view.GetPlayer(accepted.FromPlayerId).Name} and {view.GetPlayer(accepted.ToPlayerId).Name}!\x1b[0m");
            Render(view);
        }
        else if (gameEvent is GameEvent.TradeRejected rejected)
        {
            Console.WriteLine($"\x1b[91m  ✗ {view.GetPlayer(rejected.ToPlayerId).Name} rejected the trade proposal from {view.GetPlayer(rejected.FromPlayerId).Name}.\x1b[0m");
        }
        else if (gameEvent is GameEvent.GameStarted or GameEvent.TurnStarted or GameEvent.PlayerMoved or GameEvent.PropertyPurchased
            or GameEvent.RentPaid or GameEvent.TaxPaid or GameEvent.SentToJail or GameEvent.PlayerBankrupt
            or GameEvent.HouseBuilt or GameEvent.HouseSold or GameEvent.PropertyMortgaged or GameEvent.PropertyUnmortgaged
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
        if (!_hasRenderedOnce)
        {
            sb.Append("\x1b[2J\x1b[H");
            _hasRenderedOnce = true;
        }
        else
        {
            sb.Append("\x1b[H");
        }

        // Top row: positions 20..30 (Free Parking -> Go To Jail)
        sb.AppendLine(HorizontalBorder('┌', '┬', '┐'));
        sb.AppendLine(RenderRow(Enumerable.Range(20, 11).ToArray(), view, playersByPos));
        sb.AppendLine(RenderOwnerRow(Enumerable.Range(20, 11).ToArray(), view));
        sb.AppendLine(InnerBorder('├', '┴', '┤', GridSize));

        // Middle rows: left col 19..11, right col 31..39
        var centerLines = BuildCenterLines(view);
        var centerIdx = 0;
        for (var row = 0; row < 9; row++)
        {
            var leftPos = 19 - row;
            var rightPos = 31 + row;
            var centerWidth = (CellWidth * 9) + 8;

            var line1 = centerRowText(centerIdx++, centerLines, centerWidth);
            var line2 = centerRowText(centerIdx++, centerLines, centerWidth);

            sb.AppendLine($"│{FormatTileCell(view.Tiles[leftPos], leftPos, playersByPos)}│{line1}│{FormatTileCell(view.Tiles[rightPos], rightPos, playersByPos)}│");
            sb.AppendLine($"│{FormatOwnerCell(leftPos, view)}│{line2}│{FormatOwnerCell(rightPos, view)}│");

            if (row < 8)
            {
                var divLine = centerRowText(centerIdx++, centerLines, centerWidth);
                sb.AppendLine($"├{new string('─', CellWidth)}┤{divLine}├{new string('─', CellWidth)}┤");
            }
        }

        // Bottom row: positions 10..0 (Jail -> Go)
        sb.AppendLine(InnerBorder('├', '┬', '┤', GridSize));
        sb.AppendLine(RenderRow(Enumerable.Range(0, 11).Reverse().ToArray(), view, playersByPos));
        sb.AppendLine(RenderOwnerRow(Enumerable.Range(0, 11).Reverse().ToArray(), view));
        sb.AppendLine(HorizontalBorder('└', '┴', '┘'));

        sb.Append("\x1b[J");
        Console.Write(sb.ToString());
    }

    private static int VisibleLength(string text)
    {
        var len = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\x1b' && i + 1 < text.Length && text[i + 1] == '[')
            {
                while (i < text.Length && text[i] != 'm') i++;
                continue;
            }
            len++;
        }
        return len;
    }

    private string centerRowText(int index, List<string> lines, int width)
    {
        if (index >= lines.Count)
        {
            return new string(' ', width);
        }

        var text = lines[index];
        var pad = Math.Max(0, width - VisibleLength(text));
        return $" {text}{new string(' ', Math.Max(0, pad - 1))}";
    }

    private List<string> BuildCenterLines(GameView view)
    {
        var lines = new List<string>
        {
            $"MONOPOLY (UK Edition)  —  Turn {view.TurnNumber}" + (view.FreeParkingPot > 0 ? $"  [Free Parking: £{view.FreeParkingPot}]" : ""),
            new string('─', 56),
        };

        if (_lastRoll is var (d1, d2, isDouble, roller))
        {
            var (a1, a2, a3) = PipDieRows(d1);
            var (b1, b2, b3) = PipDieRows(d2);
            lines.Add("╭───────╮  ╭───────╮");
            lines.Add($"│ {a1} │  │ {b1} │  {roller} rolled {d1} + {d2} = {d1 + d2}{(isDouble ? "  DOUBLE!" : "")}");
            lines.Add($"│ {a2} │  │ {b2} │");
            lines.Add($"│ {a3} │  │ {b3} │");
            lines.Add("╰───────╯  ╰───────╯");
        }

        lines.Add("");

        // Unified player & sets table
        var colorGroups = new (ColorGroup Group, string Tag)[]
        {
            (ColorGroup.Brown, "Brn"),
            (ColorGroup.LightBlue, "LB"),
            (ColorGroup.Pink, "Pnk"),
            (ColorGroup.Orange, "Org"),
            (ColorGroup.Red, "Red"),
            (ColorGroup.Yellow, "Yel"),
            (ColorGroup.Green, "Grn"),
            (ColorGroup.DarkBlue, "DB"),
        };

        const int nameWidth = 10;
        var headerCols = string.Join(" ", colorGroups.Select(g => $"{StreetBannerColor(g.Group)}{g.Tag,-4}\x1b[0m"));
        lines.Add($"   {"Player",-nameWidth} {"Cash",6} {"Status",-6} {headerCols}");

        for (var i = 0; i < view.Players.Count; i++)
        {
            var p = view.Players[i];
            if (p.Type != AccountType.Player) continue;
            var idCol = $"{PlayerColor(i)}{PlayerMarker(i)}\x1b[0m";
            var name = p.Name.Length > nameWidth ? p.Name[..nameWidth] : p.Name.PadRight(nameWidth);
            var coloredName = $"{PlayerColor(i)}{name}\x1b[0m";
            var status = p.IsBankrupt
                ? "OUT  "
                : p.InJail
                    ? $"J(t{p.JailTurns})"
                    : p.Id == view.CurrentPlayerId
                        ? $"@{p.Position,2} ◄"
                        : $"@{p.Position,2}  ";

            var cells = colorGroups.Select(g =>
            {
                var groupTiles = view.Tiles.Where(t => t.ColorGroup == g.Group).ToList();
                var owned = groupTiles.Count(t => p.OwnedPositions.Contains(t.Position));
                if (owned == 0) return " ·  ";
                var text = owned == groupTiles.Count ? $"{owned}★" : $"{owned}";
                return $" {text,-3}";
            });
            lines.Add($"{idCol}  {coloredName} £{p.Cash,5} {status,-6} " + string.Join(" ", cells));
        }

        var bankPlayer = view.Players.FirstOrDefault(p => p.Id.IsBank);
        var bankCash = bankPlayer?.Cash ?? Math.Max(0, Monopoly.Core.Engine.GameLedger.ClassicBankTreasury - view.Players.Where(p => p.Type != AccountType.FreeParking).Sum(p => p.Cash));
        var bankCells = colorGroups.Select(g =>
        {
            var groupTiles = view.Tiles.Where(t => t.ColorGroup == g.Group).ToList();
            var unowned = groupTiles.Count(t => view.GetProperty(t.Position).OwnerId is not AccountId oid || oid.IsBank);
            return unowned == 0 ? " ·  " : $" {unowned,-3}";
        });
        lines.Add($"   {"Bank",-nameWidth} £{bankCash,5} {"",-6} " + string.Join(" ", bankCells));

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

    private static string RenderRow(int[] positions, GameView view, Dictionary<int, List<AccountSnapshot>> playersByPos) =>
        $"│{string.Join('│', positions.Select(pos => FormatTileCell(view.Tiles[pos], pos, playersByPos)))}│";

    private static string RenderOwnerRow(int[] positions, GameView view) =>
        $"│{string.Join('│', positions.Select(pos => FormatOwnerCell(pos, view)))}│";

    private static (string Top, string Mid, string Bot) PipDieRows(int value) => value switch
    {
        1 => ("     ", "  ●  ", "     "),
        2 => ("●    ", "     ", "    ●"),
        3 => ("●    ", "  ●  ", "    ●"),
        4 => ("●   ●", "     ", "●   ●"),
        5 => ("●   ●", "  ●  ", "●   ●"),
        6 => ("●   ●", "●   ●", "●   ●"),
        _ => ("     ", $"  {value}  ", "     ")
    };

    private static string BuildPortfolioSummary(AccountSnapshot player, GameView view)
    {
        var groups = view.Tiles
            .Where(t => t.ColorGroup != ColorGroup.None)
            .GroupBy(t => t.ColorGroup)
            .Select(g =>
            {
                var owned = g.Count(t => player.OwnedPositions.Contains(t.Position));
                if (owned == 0) return null;
                var total = g.Count();
                var tag = g.Key switch
                {
                    ColorGroup.Brown => "Brn",
                    ColorGroup.LightBlue => "LB",
                    ColorGroup.Pink => "Pnk",
                    ColorGroup.Orange => "Org",
                    ColorGroup.Red => "Red",
                    ColorGroup.Yellow => "Yel",
                    ColorGroup.Green => "Grn",
                    ColorGroup.DarkBlue => "DB",
                    _ => g.Key.ToString()[..3]
                };
                return owned == total ? $"{tag}:{owned}/{total}★" : $"{tag}:{owned}/{total}";
            })
            .Where(s => s is not null)
            .ToArray();

        return string.Join(" ", groups);
    }

    private static string FormatTileCell(Tile tile, int pos, Dictionary<int, List<AccountSnapshot>> playersByPos)
    {
        var label = ShortName(tile);
        var color = StreetBannerColor(tile.ColorGroup);
        var reset = color.Length > 0 ? "\x1b[0m" : "";
        var width = VisualWidth(label);
        string padded;
        if (width >= CellWidth)
        {
            padded = label;
        }
        else
        {
            var leftPad = (CellWidth - width) / 2;
            var rightPad = CellWidth - width - leftPad;
            padded = $"{new string(' ', leftPad)}{label}{new string(' ', rightPad)}";
        }
        return $"{color}{padded}{reset}";
    }

    private static int VisualWidth(string text)
    {
        var width = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                width += 2;
                i++;
            }
            else if (text[i] == '⚡')
            {
                width += 2;
            }
            else
            {
                width += 1;
            }
        }
        return width;
    }

    private static string PlayerMarker(int index) => (index + 1).ToString();

    private static string PlayerColor(int index) => PlayerColors[index % PlayerColors.Length];

    private static string FormatOwnerCell(int pos, GameView view)
    {
        var tile = view.Tiles[pos];
        var prop = view.Properties.FirstOrDefault(p => p.Position == pos);

        string? centerIcon = tile.Type switch
        {
            TileType.Station => "🚆",
            TileType.Chance => "\x1b[93m?\x1b[0m",
            TileType.CommunityChest => "📦",
            TileType.FreeParking when view.FreeParkingPot > 0 => $"\x1b[92m£{view.FreeParkingPot}\x1b[0m",
            TileType.Tax => $"\x1b[91m£{tile.TaxAmount}\x1b[0m",
            _ when tile.Id == "electric_company" => "⚡",
            _ when tile.Id == "water_works" => "💧",
            _ => null
        };
        var centerIconWidth = tile.Type switch
        {
            TileType.Chance => 1,
            TileType.FreeParking when view.FreeParkingPot > 0 => $"£{view.FreeParkingPot}".Length,
            TileType.Tax => $"£{tile.TaxAmount}".Length,
            _ => 2
        };

        // Left: occupying player IDs (no square brackets)
        var leftParts = new List<string>();
        var leftLen = 0;
        for (var i = 0; i < view.Players.Count; i++)
        {
            var p = view.Players[i];
            if (p.Type != AccountType.Player) continue;
            if (!p.IsBankrupt && p.Type == AccountType.Player && p.Position == pos)
            {
                var m = PlayerMarker(i);
                leftParts.Add($"{PlayerColor(i)}{m}\x1b[0m");
                leftLen += m.Length;
            }
        }
        var leftPart = string.Concat(leftParts);

        // Right: owner ID + house/hotel/mortgage badge
        var rightParts = new List<string>();
        var rightLen = 0;
        if (tile.Type is not (TileType.Chance or TileType.CommunityChest) && prop?.OwnerId is AccountId ownerId)
        {
            var ownerIdx = view.Players.ToList().FindIndex(p => p.Id == ownerId);
            if (ownerIdx >= 0)
            {
                var marker = PlayerMarker(ownerIdx);
                rightParts.Add($"{PlayerColor(ownerIdx)}{marker}\x1b[0m");
                rightLen += marker.Length;
            }
        }

        if (prop is not null && prop.Houses > 0)
        {
            if (prop.Houses == 5)
            {
                rightParts.Add("\x1b[91m⌂1\x1b[0m");
                rightLen += 2;
            }
            else
            {
                rightParts.Add($"\x1b[92m⌂{prop.Houses}\x1b[0m");
                rightLen += 2;
            }
        }
        else if (prop?.IsMortgaged == true)
        {
            rightParts.Add("\x1b[90mM\x1b[0m");
            rightLen += 1;
        }
        var rightPart = string.Concat(rightParts);

        string content;
        if (centerIcon is not null)
        {
            var iconStart = (CellWidth - centerIconWidth) / 2;
            var leftPad = Math.Max(0, iconStart - leftLen);
            var afterIcon = leftLen + leftPad + centerIconWidth;
            var rightPad = Math.Max(0, CellWidth - afterIcon - rightLen);
            content = $"{leftPart}{new string(' ', leftPad)}{centerIcon}{new string(' ', rightPad)}{rightPart}";
        }
        else
        {
            var pad = Math.Max(0, CellWidth - leftLen - rightLen);
            content = $"{leftPart}{new string(' ', pad)}{rightPart}";
        }

        var currentPlayer = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId && !p.IsBankrupt);
        if (currentPlayer is not null && currentPlayer.Position == pos)
        {
            return $"\x1b[48;5;238m{content}\x1b[0m";
        }

        return content;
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
        _ when tile.Type == TileType.Chance => "Chance",
        _ when tile.Type == TileType.CommunityChest => "Community",
        _ => tile.Name[..Math.Min(CellWidth, tile.Name.Length)]
    };

    private static string StreetBannerColor(ColorGroup group) => group switch
    {
        ColorGroup.Brown => "\x1b[48;5;94;97m",          // Brown bg, white text
        ColorGroup.LightBlue => "\x1b[48;5;117;38;5;16m", // Light blue bg, pure black text
        ColorGroup.Pink => "\x1b[48;5;205;38;5;16m",      // Pink bg, pure black text
        ColorGroup.Orange => "\x1b[48;5;208;38;5;16m",    // Orange bg, pure black text
        ColorGroup.Red => "\x1b[48;5;196;97m",            // Red bg, white text
        ColorGroup.Yellow => "\x1b[48;5;226;38;5;16m",    // Yellow bg, pure black text
        ColorGroup.Green => "\x1b[48;5;34;38;5;16m",      // Green bg, pure black text
        ColorGroup.DarkBlue => "\x1b[48;5;18;97m",        // Dark blue bg, white text
        _ => ""
    };

    private static string FormatTrade(
        int offeredCash,
        IReadOnlyList<int>? offeredPositions,
        int requestedCash,
        IReadOnlyList<int>? requestedPositions,
        GameView view)
    {
        var offer = new List<string>();
        if (offeredCash > 0) offer.Add($"£{offeredCash}");
        if (offeredPositions is { Count: > 0 })
            offer.AddRange(offeredPositions.Select(p => view.Tiles[p].Name));

        var request = new List<string>();
        if (requestedCash > 0) request.Add($"£{requestedCash}");
        if (requestedPositions is { Count: > 0 })
            request.AddRange(requestedPositions.Select(p => view.Tiles[p].Name));

        var offerStr = offer.Count > 0 ? string.Join(", ", offer) : "nothing";
        var reqStr = request.Count > 0 ? string.Join(", ", request) : "nothing";
        return $"{offerStr} for {reqStr}";
    }

    private static string? FormatEvent(GameEvent gameEvent, GameView view)
    {
        string Name(AccountId id) => view.GetPlayer(id).Name;
        return gameEvent switch
        {
            GameEvent.GameStarted e => $"Started: {string.Join(", ", e.Players.Select(p => p.Name))}",
            GameEvent.DiceRolled e => $"{Name(e.AccountId)} rolled {e.Die1}+{e.Die2}{(e.IsDouble ? " (double)" : "")}",
            GameEvent.PlayerMoved e => $"{Name(e.AccountId)} -> {view.Tiles[e.ToPosition].Name}{(e.PassedGo ? " (+£200)" : "")}",
            GameEvent.PropertyPurchased e => $"{Name(e.AccountId)} bought {e.TileName} (£{e.Price})",
            GameEvent.PropertyDeclined e => $"{Name(e.AccountId)} declined {e.TileName}",
            GameEvent.RentPaid e => $"{Name(e.FromPlayerId)} paid £{e.Amount} rent to {Name(e.ToPlayerId)}",
            GameEvent.TaxPaid e => $"{Name(e.AccountId)} paid £{e.Amount} ({e.TileName})",
            GameEvent.CardDrawn e => $"{Name(e.AccountId)} {e.Deck}: {e.Text}",
            GameEvent.SentToJail e => $"{Name(e.AccountId)} sent to Jail!",
            GameEvent.ReleasedFromJail e => $"{Name(e.AccountId)} left Jail ({e.Reason})",
            GameEvent.HouseBuilt e => $"{Name(e.AccountId)} built on {e.TileName} (lvl {e.NewHouseCount}, -£{e.Cost})",
            GameEvent.HouseSold e => $"{Name(e.AccountId)} sold house on {e.TileName} (lvl {e.NewHouseCount}, +£{e.Refund})",
            GameEvent.PropertyMortgaged e => $"{Name(e.AccountId)} mortgaged {e.TileName} (+£{e.AmountReceived})",
            GameEvent.PropertyUnmortgaged e => $"{Name(e.AccountId)} unmortgaged {e.TileName} (-£{e.Cost})",
            GameEvent.AuctionStarted e => $"Auction started for {e.TileName}",
            GameEvent.BidPlaced e => $"{Name(e.AccountId)} bid £{e.Amount}",
            GameEvent.AuctionWon e => $"{Name(e.WinnerId)} won {e.TileName} auction for £{e.Amount}",
            GameEvent.AuctionNoSale e => $"No bids for {e.TileName}",
            GameEvent.FreeParkingCollected e => $"{Name(e.AccountId)} collected £{e.Amount} from Free Parking!",
            GameEvent.TradeAccepted e => $"{Name(e.FromPlayerId)} traded with {Name(e.ToPlayerId)} ({FormatTrade(e.OfferedCash, e.OfferedPositions, e.RequestedCash, e.RequestedPositions, view)})",
            GameEvent.TradeRejected e => $"{Name(e.ToPlayerId)} rejected trade from {Name(e.FromPlayerId)} ({FormatTrade(e.OfferedCash, e.OfferedPositions, e.RequestedCash, e.RequestedPositions, view)})",
            GameEvent.PlayerBankrupt e => $"{Name(e.AccountId)} went BANKRUPT!",
            GameEvent.GameEnded e => $"Game over ({e.TotalTurns} turns). Winner: {Name(e.WinnerId)} (£{view.GetPlayer(e.WinnerId).Cash})",
            _ => null
        };
    }
}
