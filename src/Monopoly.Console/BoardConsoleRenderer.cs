using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;

namespace Monopoly.ConsoleApp;

public sealed class BoardConsoleRenderer : IGameRenderer
{
    private const int CellWidth = 10;
    private const int ExtraCardLines = 2;
    private const int MaxLogLines = 31;
    private const int GridSize = 11;
    internal enum PillLayout
    {
        /// <summary>2-line cards: visitors + icon + owner share row 2.</summary>
        Compact,
        /// <summary>3-line cards: visitors + owner share the bottom row.</summary>
        BottomRow,
        /// <summary>4-line cards: visitors form an L-shape along the bottom-left perimeter.</summary>
        PerimeterL
    }

    internal static PillLayout GetPillLayout(int extraCardLines) => extraCardLines switch
    {
        <= 0 => PillLayout.Compact,
        1 => PillLayout.BottomRow,
        _ => PillLayout.PerimeterL
    };

    internal int? ExtraCardLinesOverride { get; set; }

    private int GetExtraCardLines()
    {
        if (ExtraCardLinesOverride is int ov)
            return ov;
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
            return ExtraCardLines;
        var h = Console.WindowHeight;
        return h >= 68 ? 2 : h >= 56 ? 1 : 0;
    }

    private readonly Queue<string> _log = new();
    private readonly List<string> _history = [];
    private readonly int _delayMs;
    private readonly string _logFilePath;
    private readonly string _jsonlFilePath;
    private bool _hasRenderedOnce;
    private GameView? _lastView;
    private readonly Lock _renderLock = new();
    private readonly System.Runtime.InteropServices.PosixSignalRegistration? _winchRegistration;
    private readonly Timer? _resizeTimer;
    private int _lastWindowWidth;
    private int _lastWindowHeight;
    private (int Die1, int Die2, bool IsDouble, string PlayerName)? _lastRoll;

    private static readonly string[] PlayerColors =
    [
        Ansi.BrightCyan,    // Player 1
        Ansi.BrightYellow,  // Player 2
        Ansi.BrightMagenta, // Player 3
        Ansi.BrightGreen,   // Player 4
        Ansi.BrightRed,     // Player 5
        Ansi.BrightBlue,    // Player 6
    ];

    public BoardConsoleRenderer(int delayMs = 0, string? logFilePath = null)
    {
        _delayMs = delayMs;
        var dir = Path.Combine(Path.GetTempPath(), "monopoly");
        Directory.CreateDirectory(dir);
        var gameStamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
        _logFilePath = logFilePath ?? Path.Combine(dir, $"game_{gameStamp}.log");
        _jsonlFilePath = Path.ChangeExtension(_logFilePath, ".jsonl");
        if (!Console.IsInputRedirected && !Console.IsOutputRedirected)
        {
            _lastWindowWidth = Console.WindowWidth;
            _lastWindowHeight = Console.WindowHeight;
            if (!OperatingSystem.IsWindows())
            {
                _winchRegistration = System.Runtime.InteropServices.PosixSignalRegistration.Create(
                    System.Runtime.InteropServices.PosixSignal.SIGWINCH,
                    ctx =>
                    {
                        ctx.Cancel = false;
                        if (_lastView is not null)
                        {
                            Render(_lastView, forceClear: true);
                        }
                    });
            }
            else
            {
                _resizeTimer = new Timer(_ =>
                {
                    if (_lastView is null) return;
                    var w = Console.WindowWidth;
                    var h = Console.WindowHeight;
                    if (w != _lastWindowWidth || h != _lastWindowHeight)
                    {
                        _lastWindowWidth = w;
                        _lastWindowHeight = h;
                        Render(_lastView, forceClear: true);
                    }
                }, null, 250, 250);
            }
        }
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
            Console.WriteLine($"{Ansi.BrightGreen}  ✓ Trade accepted between {view.GetPlayer(accepted.FromPlayerId).Name} and {view.GetPlayer(accepted.ToPlayerId).Name}!{Ansi.Reset}");
            Render(view);
        }
        else if (gameEvent is GameEvent.TradeRejected rejected)
        {
            Console.WriteLine($"{Ansi.BrightRed}  ✗ {view.GetPlayer(rejected.ToPlayerId).Name} rejected the trade proposal from {view.GetPlayer(rejected.FromPlayerId).Name}.{Ansi.Reset}");
        }
        else if (gameEvent is not (GameEvent.DiceRolled or GameEvent.PropertyDeclined
            or GameEvent.AuctionStarted or GameEvent.BidPlaced or GameEvent.AuctionNoSale))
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

    private void Render(GameView view, bool forceClear = false)
    {
        lock (_renderLock)
        {
            _lastView = view;
            var playersByPos = view.Players
            .Where(p => !p.IsBankrupt)
            .GroupBy(p => p.Position)
            .ToDictionary(g => g.Key, g => g.ToList());

        var sb = new System.Text.StringBuilder();
        if (!_hasRenderedOnce || forceClear)
        {
            sb.Append(Ansi.ClearScreen);
            _hasRenderedOnce = true;
        }
        else
        {
            sb.Append(Ansi.Home);
        }

        // Top row: positions 20..30 (Free Parking -> Go To Jail)
        var extraCardLines = GetExtraCardLines();
        var emptyCell = new string(' ', CellWidth);
        var emptyRow = $"│{string.Join("│", Enumerable.Repeat(emptyCell, GridSize))}│";
        sb.AppendLine(HorizontalBorder('┌', '┬', '┐'));
        sb.AppendLine(RenderRow(Enumerable.Range(20, 11).ToArray(), view, playersByPos));
        sb.AppendLine(RenderOwnerRow(Enumerable.Range(20, 11).ToArray(), view, extraCardLines));
        for (var e = 0; e < extraCardLines - 1; e++)
            sb.AppendLine($"│{string.Join("│", Enumerable.Range(20, 11).Select(p => FormatMiddleCell(p, view)))}│");
        if (extraCardLines >= 1)
            sb.AppendLine($"│{string.Join("│", Enumerable.Range(20, 11).Select(p => FormatBottomCell(p, view, extraCardLines)))}│");
        sb.AppendLine(InnerBorder('├', '┴', '┤', GridSize));

        // Middle rows: left col 19..11, right col 31..39
        var centerLines = BuildCenterLines(view, extraCardLines);
        var centerIdx = 0;
        for (var row = 0; row < 9; row++)
        {
            var leftPos = 19 - row;
            var rightPos = 31 + row;
            var centerWidth = (CellWidth * 9) + 8;

            var line1 = centerRowText(centerIdx++, centerLines, centerWidth);
            var line2 = centerRowText(centerIdx++, centerLines, centerWidth);

            sb.AppendLine($"│{FormatTileCell(view.Tiles[leftPos], leftPos, playersByPos)}│{line1}│{FormatTileCell(view.Tiles[rightPos], rightPos, playersByPos)}│");
            sb.AppendLine($"│{FormatOwnerCell(leftPos, view, extraCardLines)}│{line2}│{FormatOwnerCell(rightPos, view, extraCardLines)}│");
            for (var e = 0; e < extraCardLines - 1; e++)
            {
                var extraLine = centerRowText(centerIdx++, centerLines, centerWidth);
                sb.AppendLine($"│{FormatMiddleCell(leftPos, view)}│{extraLine}│{FormatMiddleCell(rightPos, view)}│");
            }
            if (extraCardLines >= 1)
            {
                var bottomCenter = centerRowText(centerIdx++, centerLines, centerWidth);
                sb.AppendLine($"│{FormatBottomCell(leftPos, view, extraCardLines)}│{bottomCenter}│{FormatBottomCell(rightPos, view, extraCardLines)}│");
            }

            if (row < 8)
            {
                var divLine = centerRowText(centerIdx++, centerLines, centerWidth);
                sb.AppendLine($"├{new string('─', CellWidth)}┤{divLine}├{new string('─', CellWidth)}┤");
            }
        }

        // Bottom row: positions 10..0 (Jail -> Go)
        sb.AppendLine(InnerBorder('├', '┬', '┤', GridSize));
        sb.AppendLine(RenderRow(Enumerable.Range(0, 11).Reverse().ToArray(), view, playersByPos));
        sb.AppendLine(RenderOwnerRow(Enumerable.Range(0, 11).Reverse().ToArray(), view, extraCardLines));
        for (var e = 0; e < extraCardLines - 1; e++)
            sb.AppendLine($"│{string.Join("│", Enumerable.Range(0, 11).Reverse().Select(p => FormatMiddleCell(p, view)))}│");
        if (extraCardLines >= 1)
            sb.AppendLine($"│{string.Join("│", Enumerable.Range(0, 11).Reverse().Select(p => FormatBottomCell(p, view, extraCardLines)))}│");
        sb.AppendLine(HorizontalBorder('└', '┴', '┘'));

        sb.Append(Ansi.ClearToEnd);
        Console.Write(sb.ToString());
        }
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
        var isLeft = text.StartsWith('\x01');
        if (isLeft)
            text = text[1..];
        var pad = Math.Max(0, width - VisibleLength(text));
        if (isLeft)
            return $" {text}{new string(' ', Math.Max(0, pad - 1))}";
        var leftPad = pad / 2;
        var rightPad = pad - leftPad;
        return $"{new string(' ', leftPad)}{text}{new string(' ', rightPad)}";
    }

    private List<string> BuildCenterLines(GameView view, int extraCardLines = ExtraCardLines)
    {
        var lines = new List<string>
        {
            $"MONOPOLY (UK Edition)  —  Turn {view.TurnNumber}" + (view.FreeParkingPot > 0 ? $"  [Free Parking: £{view.FreeParkingPot}]" : ""),
            new string('─', 56),
        };

        var diceLines = _lastRoll is var (d1, d2, isDouble, roller)
            ? FormatDice(d1, d2, isDouble, roller, GetPillLayout(extraCardLines))
            : [];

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
        var headerCols = string.Join(" ", colorGroups.Select(g => $"{StreetBannerColor(g.Group)}{g.Tag,-4}{Ansi.Reset}"));
        var houseHeader = $"{Ansi.BrightGreen}⌂{Ansi.Reset}";
        var hotelHeader = $"{Ansi.BrightRed}⌂{Ansi.Reset}";
        lines.Add($"   {"Player",-nameWidth} {"Cash",6} {"Worth",6} {"Status",-6} {headerCols}  {houseHeader}  {hotelHeader}");

        for (var i = 0; i < view.Players.Count; i++)
        {
            var p = view.Players[i];
            if (p.Type != AccountType.Player) continue;
            var idCol = $"{PlayerColor(i)}{PlayerMarker(i)}{Ansi.Reset}";
            var name = p.Name.Length > nameWidth ? p.Name[..nameWidth] : p.Name.PadRight(nameWidth);
            var coloredName = $"{PlayerColor(i)}{name}{Ansi.Reset}";
            var status = p.IsBankrupt
                ? "OUT  "
                : p.InJail
                    ? $"J{ToSuperscript(p.JailTurns)}"
                    : p.Id == view.CurrentPlayerId
                        ? $"@{p.Position,2} ◄"
                        : $"@{p.Position,2}  ";
            var propValue = p.OwnedPositions.Sum(pos =>
            {
                var prop = view.GetProperty(pos);
                var tile = view.Tiles[pos];
                return (prop.IsMortgaged ? tile.MortgageValue : tile.Price) + (prop.Houses * tile.HouseCost);
            });
            var netWorth = p.Cash + propValue;
            var playerHouses = p.OwnedPositions.Select(view.GetProperty).Where(pr => pr.Houses is >= 1 and <= 4).Sum(pr => pr.Houses);
            var playerHotels = p.OwnedPositions.Select(view.GetProperty).Count(pr => pr.Houses == 5);

            var cells = colorGroups.Select(g =>
            {
                var groupTiles = view.Tiles.Where(t => t.ColorGroup == g.Group).ToList();
                var owned = groupTiles.Count(t => p.OwnedPositions.Contains(t.Position));
                if (owned == 0) return " ·  ";
                var text = owned == groupTiles.Count ? $"{owned}★" : $"{owned}";
                return $" {text,-3}";
            });
            lines.Add($"{idCol}  {coloredName} £{p.Cash,5} £{netWorth,5} {status,-6} " + string.Join(" ", cells) + $" {playerHouses,2} {playerHotels,2}");
        }

        var bankPlayer = view.Players.FirstOrDefault(p => p.Id.IsBank);
        var bankCash = bankPlayer?.Cash ?? Math.Max(0, Monopoly.Core.Engine.GameLedger.ClassicBankTreasury - view.Players.Where(p => p.Type != AccountType.FreeParking).Sum(p => p.Cash));
        var bankCells = colorGroups.Select(g =>
        {
            var groupTiles = view.Tiles.Where(t => t.ColorGroup == g.Group).ToList();
            var unowned = groupTiles.Count(t => view.GetProperty(t.Position).OwnerId is not AccountId oid || oid.IsBank);
            return unowned == 0 ? " ·  " : $" {unowned,-3}";
        });
        lines.Add($"   {"Bank",-nameWidth} £{bankCash,5} {"",6} {"",-6} " + string.Join(" ", bankCells) + $" {view.AvailableHouses,2} {view.AvailableHotels,2}");

        lines.Add("");
        var totalCenterRows = 9 * (2 + extraCardLines) + 8;
        // Reserve 1 blank clearance line + 1 legend line at the bottom
        var maxEventAreaRows = Math.Max(1, totalCenterRows - lines.Count - 2);
        var visibleEntries = _log.TakeLast(Math.Max(0, maxEventAreaRows - 1)).ToList();
        var eventRows = new List<string> { $"{Ansi.Gray}Recent events:{Ansi.Reset}" };
        foreach (var entry in visibleEntries)
        {
            eventRows.Add($"{Ansi.Gray}  • {(entry.Length > 62 ? entry[..59] + "..." : entry)}{Ansi.Reset}");
        }
        var combinedRows = Math.Min(maxEventAreaRows, Math.Max(eventRows.Count, diceLines.Count));
        var diceStartRow = Math.Max(0, (combinedRows - diceLines.Count) / 2);
        var innerW = (CellWidth * 9) + 8 - 3; // 1 char left margin, 2 chars right margin
        var diceW = diceLines.Count > 0 ? diceLines.Max(d => VisibleLength(d)) : 0;
        for (var r = 0; r < combinedRows; r++)
        {
            var left = r < eventRows.Count ? eventRows[r] : "";
            var diceIdx = r - diceStartRow;
            var right = diceIdx >= 0 && diceIdx < diceLines.Count ? diceLines[diceIdx] : "";
            if (right.Length > 0)
            {
                var rightPad = (diceW - VisibleLength(right)) / 2;
                var centeredDice = $"{new string(' ', rightPad)}{right}{new string(' ', diceW - VisibleLength(right) - rightPad)}";
                var gap = Math.Max(2, innerW - VisibleLength(left) - diceW);
                lines.Add($"\x01{left}{new string(' ', gap)}{centeredDice}");
            }
            else
            {
                lines.Add($"\x01{left}");
            }
        }

        while (lines.Count < totalCenterRows - 1)
            lines.Add("");
        lines.Add($"{Ansi.Gray}❶ Visitor   ① Owner   {Ansi.BrightGreen}⌂1-4{Ansi.Gray} Houses   {Ansi.BrightRed}⌂1{Ansi.Gray} Hotel   M Mortgaged{Ansi.Reset}");

        return lines;
    }

    private static string HorizontalBorder(char left, char mid, char right) =>
        $"{left}{string.Join(mid, Enumerable.Repeat(new string('─', CellWidth), GridSize))}{right}";

    private static string InnerBorder(char left, char mid, char right, int cols) =>
        $"{left}{new string('─', CellWidth)}┼{string.Join(mid, Enumerable.Repeat(new string('─', CellWidth), cols - 2))}┼{new string('─', CellWidth)}{right}";

    private static string RenderRow(int[] positions, GameView view, Dictionary<int, List<AccountSnapshot>> playersByPos) =>
        $"│{string.Join('│', positions.Select(pos => FormatTileCell(view.Tiles[pos], pos, playersByPos)))}│";

    private static string RenderOwnerRow(int[] positions, GameView view, int extraCardLines = ExtraCardLines) =>
        $"│{string.Join('│', positions.Select(pos => FormatOwnerCell(pos, view, extraCardLines)))}│";

    internal static IReadOnlyList<string> FormatDice(int d1, int d2, bool isDouble, string roller, PillLayout layout)
    {
        var (a1, a2, a3) = PipDieRows(d1);
        var (b1, b2, b3) = PipDieRows(d2);
        var sum = $"{d1 + d2}{(isDouble ? "!" : "")}";

        return layout == PillLayout.Compact
            ? [
                $"{roller} rolled {sum}",
                "╭───────╮  ╭───────╮",
                $"│ {a1} │  │ {b1} │",
                $"│ {a2} │  │ {b2} │",
                $"│ {a3} │  │ {b3} │",
                "╰───────╯  ╰───────╯",
            ]
            : [
                roller,
                "Rolled",
                sum,
                "",
                "╭───────╮",
                $"│ {a1} │",
                $"│ {a2} │",
                $"│ {a3} │",
                "╰───────╯",
                "",
                "╭───────╮",
                $"│ {b1} │",
                $"│ {b2} │",
                $"│ {b3} │",
                "╰───────╯",
            ];
    }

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
        var reset = color.Length > 0 ? Ansi.Reset : "";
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

    private static string PlayerMarker(int index) => index switch
    {
        0 => "❶",
        1 => "❷",
        2 => "❸",
        3 => "❹",
        4 => "❺",
        5 => "❻",
        _ => (index + 1).ToString()
    };

    private static string ToSuperscript(int n) => n switch
    {
        0 => "⁰",
        1 => "¹",
        2 => "²",
        3 => "³",
        _ => n.ToString()
    };

    private static string OwnerMarker(int index) => index switch
    {
        0 => "①",
        1 => "②",
        2 => "③",
        3 => "④",
        4 => "⑤",
        5 => "⑥",
        _ => (index + 1).ToString()
    };

    private static string PlayerColor(int index) => PlayerColors[index % PlayerColors.Length];

    private static ((string Part, int Len) Row2, (string Part, int Len) Row3, (string Part, int Len) Bottom) SplitVisitors(int pos, GameView view)
    {
        var visitors = new List<(string Part, int Len)>();
        for (var i = 0; i < view.Players.Count; i++)
        {
            var p = view.Players[i];
            if (p.Type != AccountType.Player || p.IsBankrupt || p.Position != pos) continue;
            var m = PlayerMarker(i);
            visitors.Add(($"{PlayerColor(i)}{m}{Ansi.Reset}", m.Length));
        }

        if (visitors.Count == 0)
            return (("", 0), ("", 0), ("", 0));

        var row2 = visitors.Count >= 4 ? visitors[0] : ("", 0);
        var row3 = visitors.Count switch
        {
            >= 4 => visitors[1],
            >= 2 => visitors[0],
            _ => ("", 0)
        };
        var skip = visitors.Count switch
        {
            >= 4 => 2,
            >= 2 => 1,
            _ => 0
        };
        var bottomList = visitors.Skip(skip).ToList();
        var bottomPart = string.Join(" ", bottomList.Select(v => v.Part));
        var bottomLen = bottomList.Sum(v => v.Len) + Math.Max(0, bottomList.Count - 1);
        return (row2, row3, (bottomPart, bottomLen));
    }

    private static string FormatMiddleCell(int pos, GameView view)
    {
        var (_, row3, _) = SplitVisitors(pos, view);
        return $"{row3.Part}{new string(' ', Math.Max(0, CellWidth - row3.Len))}";
    }

    internal static string FormatBottomCell(int pos, GameView view, int extraCardLines = ExtraCardLines)
    {
        var tile = view.Tiles[pos];
        var prop = view.Properties.FirstOrDefault(p => p.Position == pos);

        string leftPart;
        int leftLen;
        if (GetPillLayout(extraCardLines) == PillLayout.BottomRow)
        {
            var visitors = new List<(string Part, int Len)>();
            for (var i = 0; i < view.Players.Count; i++)
            {
                var p = view.Players[i];
                if (p.Type != AccountType.Player || p.IsBankrupt || p.Position != pos) continue;
                var m = PlayerMarker(i);
                visitors.Add(($"{PlayerColor(i)}{m}{Ansi.Reset}", m.Length));
            }
            leftPart = string.Join(" ", visitors.Select(v => v.Part));
            leftLen = visitors.Sum(v => v.Len) + Math.Max(0, visitors.Count - 1);
        }
        else
        {
            var (_, _, bottom) = SplitVisitors(pos, view);
            leftPart = bottom.Part;
            leftLen = bottom.Len;
        }

        var rightPart = "";
        var rightLen = 0;
        if (tile.Type is not (TileType.Chance or TileType.CommunityChest) && prop?.OwnerId is AccountId ownerId)
        {
            var ownerIdx = view.Players.ToList().FindIndex(p => p.Id == ownerId);
            if (ownerIdx >= 0)
            {
                var marker = OwnerMarker(ownerIdx);
                rightPart = $"{PlayerColor(ownerIdx)}{marker}{Ansi.Reset} ";
                rightLen = marker.Length + 1;
            }
        }

        var pad = Math.Max(0, CellWidth - leftLen - rightLen);
        return $"{leftPart}{new string(' ', pad)}{rightPart}";
    }

    internal static string FormatOwnerCell(int pos, GameView view, int extraCardLines = ExtraCardLines)
    {
        var tile = view.Tiles[pos];
        var prop = view.Properties.FirstOrDefault(p => p.Position == pos);

        string? centerIcon = tile.Type switch
        {
            TileType.Go => "🏁",
            TileType.Jail => "🔒",
            TileType.GoToJail => "👮",
            TileType.Station => "🚆",
            TileType.Chance => $"{Ansi.BrightYellow}?{Ansi.Reset}",
            TileType.CommunityChest => "📦",
            TileType.FreeParking when view.FreeParkingPot > 0 => $"{Ansi.BrightGreen}£{view.FreeParkingPot}{Ansi.Reset}",
            TileType.FreeParking => $"{Ansi.Fg256(21)}▐{Ansi.Bg256(21)}{Ansi.BrightWhite}P{Ansi.Reset}{Ansi.Fg256(21)}▌{Ansi.Reset}",
            TileType.Tax => $"{Ansi.BrightRed}£{tile.TaxAmount}{Ansi.Reset}",
            _ when tile.Id == "electric_company" => "⚡",
            _ when tile.Id == "water_works" => "💧",
            _ => null
        };
        var centerIconWidth = tile.Type switch
        {
            TileType.Chance => 1,
            TileType.FreeParking when view.FreeParkingPot > 0 => $"£{view.FreeParkingPot}".Length,
            TileType.FreeParking => 3,
            TileType.Tax => $"£{tile.TaxAmount}".Length,
            _ => 2
        };

        // Row 2: visitor pills (Compact: all; PerimeterL: optional row-2 overflow) + center icon + owner/house/mortgage
        var layout = GetPillLayout(extraCardLines);
        string leftPart;
        int leftLen;
        var compactOverflowRight = new List<(string Part, int Len)>();
        if (layout == PillLayout.Compact)
        {
            var visitors = new List<(string Part, int Len)>();
            for (var i = 0; i < view.Players.Count; i++)
            {
                var p = view.Players[i];
                if (p.Type != AccountType.Player || p.IsBankrupt || p.Position != pos) continue;
                var m = PlayerMarker(i);
                visitors.Add(($"{PlayerColor(i)}{m}{Ansi.Reset}", m.Length));
            }
            var hasCenterIcon = tile.Type is TileType.Go or TileType.Jail or TileType.GoToJail or TileType.FreeParking
                or TileType.Station or TileType.Chance or TileType.CommunityChest or TileType.Tax
                || tile.Id is "electric_company" or "water_works";
            if (hasCenterIcon && visitors.Count > 3)
            {
                var leftVisitors = visitors.Take(3).ToList();
                compactOverflowRight = visitors.Skip(3).ToList();
                leftPart = string.Concat(leftVisitors.Select(v => v.Part));
                leftLen = leftVisitors.Sum(v => v.Len);
            }
            else
            {
                var sep = visitors.Count <= 4 ? " " : "";
                leftPart = string.Join(sep, visitors.Select(v => v.Part));
                leftLen = visitors.Sum(v => v.Len) + (sep.Length * Math.Max(0, visitors.Count - 1));
            }
        }
        else
        {
            var (row2Left, _, _) = SplitVisitors(pos, view);
            leftPart = row2Left.Part;
            leftLen = row2Left.Len;
        }

        // Right: compact overflow visitors + owner pill (compact 2-line mode only) + house/hotel/mortgage badge
        var rightParts = new List<string>();
        var rightLen = 0;
        if (compactOverflowRight.Count > 0)
        {
            rightParts.AddRange(compactOverflowRight.Select(v => v.Part));
            rightLen += compactOverflowRight.Sum(v => v.Len);
        }
        if (layout == PillLayout.Compact && tile.Type is not (TileType.Chance or TileType.CommunityChest) && prop?.OwnerId is AccountId compactOwnerId)
        {
            var ownerIdx = view.Players.ToList().FindIndex(p => p.Id == compactOwnerId);
            if (ownerIdx >= 0)
            {
                var marker = OwnerMarker(ownerIdx);
                var padRight = compactOverflowRight.Count == 0 ? " " : "";
                rightParts.Add($"{PlayerColor(ownerIdx)}{marker}{Ansi.Reset}{padRight}");
                rightLen += marker.Length + padRight.Length;
            }
        }

        if (prop is not null && prop.Houses > 0)
        {
            if (prop.Houses == 5)
            {
                rightParts.Add($"{Ansi.BrightRed}⌂1{Ansi.Reset}");
                rightLen += 2;
            }
            else
            {
                rightParts.Add($"{Ansi.BrightGreen}⌂{prop.Houses}{Ansi.Reset}");
                rightLen += 2;
            }
        }
        else if (prop?.IsMortgaged == true)
        {
            rightParts.Add($"{Ansi.Gray}M{Ansi.Reset}");
            rightLen += 1;
        }
        var rightPart = string.Concat(rightParts);

        string content;
        if (centerIcon is not null)
        {
            var iconStart = (CellWidth - centerIconWidth) / 2;
            var leftPad = Math.Max(leftLen > 0 ? 1 : 0, iconStart - leftLen);
            var afterIcon = leftLen + leftPad + centerIconWidth;
            var rightPad = Math.Max(0, CellWidth - afterIcon - rightLen);
            content = $"{leftPart}{new string(' ', leftPad)}{centerIcon}{new string(' ', rightPad)}{rightPart}";
        }
        else
        {
            var pad = Math.Max(0, CellWidth - leftLen - rightLen);
            content = $"{leftPart}{new string(' ', pad)}{rightPart}";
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
        ColorGroup.Brown => $"{Ansi.Bg256(94)}{Ansi.BrightWhite}",    // Brown bg, white text
        ColorGroup.LightBlue => $"{Ansi.Bg256(117)}{Ansi.Fg256(16)}", // Light blue bg, pure black text
        ColorGroup.Pink => $"{Ansi.Bg256(205)}{Ansi.Fg256(16)}",      // Pink bg, pure black text
        ColorGroup.Orange => $"{Ansi.Bg256(208)}{Ansi.Fg256(16)}",    // Orange bg, pure black text
        ColorGroup.Red => $"{Ansi.Bg256(196)}{Ansi.BrightWhite}",     // Red bg, white text
        ColorGroup.Yellow => $"{Ansi.Bg256(226)}{Ansi.Fg256(16)}",    // Yellow bg, pure black text
        ColorGroup.Green => $"{Ansi.Bg256(34)}{Ansi.Fg256(16)}",      // Green bg, pure black text
        ColorGroup.DarkBlue => $"{Ansi.Bg256(18)}{Ansi.BrightWhite}", // Dark blue bg, white text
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
