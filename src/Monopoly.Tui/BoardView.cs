using Monopoly.Core.Model;
using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Attribute = Terminal.Gui.Drawing.Attribute;

namespace Monopoly.Tui;

public sealed class BoardView : View
{
    public static string ActiveEditionName { get; set; } = "UK Edition";
    public static string ActiveCurrencySymbol { get; set; } = "£";
    public static AccountId? LocalPlayerId { get; set; }

    private const int CellWidth = 10;
    private static readonly string[] SolidPills = ["❶", "❷", "❸", "❹", "❺", "❻"];
    private static readonly string[] OutlinePills = ["①", "②", "③", "④", "⑤", "⑥"];

    private static readonly Color[] PlayerColors =
    [
        Color.BrightCyan,
        Color.BrightYellow,
        Color.BrightMagenta,
        Color.BrightGreen,
        Color.BrightRed,
        Color.BrightBlue,
    ];

    private static readonly Dictionary<ColorGroup, (Color Bg, Color Fg)> GroupColors = new()
    {
        [ColorGroup.Brown] = (new Color(139, 69, 19), Color.White),
        [ColorGroup.LightBlue] = (new Color(135, 206, 250), Color.Black),
        [ColorGroup.Pink] = (new Color(255, 105, 180), Color.Black),
        [ColorGroup.Orange] = (new Color(255, 165, 0), Color.Black),
        [ColorGroup.Red] = (new Color(220, 20, 60), Color.White),
        [ColorGroup.Yellow] = (new Color(255, 215, 0), Color.Black),
        [ColorGroup.Green] = (new Color(0, 128, 0), Color.White),
        [ColorGroup.DarkBlue] = (new Color(0, 0, 139), Color.White),
    };

    private static readonly Dictionary<int, string> ShortNames = new()
    {
        [0] = "GO +£200",
        [1] = "Old Kent",
        [2] = "Community",
        [3] = "Whitechpl",
        [4] = "Inc Tax",
        [5] = "Kings X",
        [6] = "Angel Isl",
        [7] = "Chance",
        [8] = "Euston Rd",
        [9] = "Pentnvl",
        [10] = "JAIL/Vis",
        [11] = "Pall Mall",
        [12] = "Electric",
        [13] = "Whitehall",
        [14] = "Northmbr",
        [15] = "Marylebne",
        [16] = "Bow St",
        [17] = "Community",
        [18] = "Marlboro",
        [19] = "Vine St",
        [20] = "FREE PRK",
        [21] = "Strand",
        [22] = "Chance",
        [23] = "Fleet St",
        [24] = "Trafalgar",
        [25] = "Fenchurch",
        [26] = "Leicester",
        [27] = "Coventry",
        [28] = "Water Wk",
        [29] = "Piccadlly",
        [30] = "GO JAIL!",
        [31] = "Regent St",
        [32] = "Oxford St",
        [33] = "Community",
        [34] = "Bond St",
        [35] = "Lpool St",
        [36] = "Chance",
        [37] = "Park Lane",
        [38] = "Super Tax",
        [39] = "Mayfair",
    };

    internal static (Color Bg, Color Fg) GetGroupColors(ColorGroup group) =>
        GroupColors.TryGetValue(group, out var c) ? c : (Color.Gray, Color.White);

    public static Color GetGroupAccentColor(ColorGroup group, Color bg)
    {
        var accent = GetGroupColors(group).Bg;
        var bgLum = 0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B;
        var fgLum = 0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B;

        if (bgLum < 128 && fgLum < 70)
            return new Color(
                (byte)Math.Min(255, accent.R + (255 - accent.R) * 0.45),
                (byte)Math.Min(255, accent.G + (255 - accent.G) * 0.45),
                (byte)Math.Min(255, accent.B + (255 - accent.B) * 0.45));

        if (bgLum >= 128 && fgLum > 180)
            return new Color(
                (byte)(accent.R * 0.55),
                (byte)(accent.G * 0.55),
                (byte)(accent.B * 0.55));

        return accent;
    }

    private bool _isDimmed;
    public bool IsDimmed
    {
        get => _isDimmed;
        set
        {
            if (_isDimmed == value) return;
            _isDimmed = value;
            SetScheme(value
                ? new Scheme(new Attribute(
                    MonopolyTheme.EffectiveDimFg,
                    MonopolyTheme.EffectiveDimBg))
                : null);
            SetNeedsDraw();
        }
    }

    private IReadOnlyDictionary<int, Color>? _highlightedPositions;
    public IReadOnlyDictionary<int, Color>? HighlightedPositions
    {
        get => _highlightedPositions;
        set
        {
            _highlightedPositions = value;
            SetNeedsDraw();
        }
    }

    public enum DiceSpinAxis { Horizontal, Vertical }
    public readonly record struct DieSpinFrame(int From, int To, int Split, DiceSpinAxis Axis, bool Reverse);

    public int StatsTableBottomY { get; private set; }
    public static (int X, int Y) BoardOrigin { get; set; }
    public (DieSpinFrame D1, DieSpinFrame D2)? DiceSpinState { get; set; }
    public int BoardBottomY { get; private set; }

    private int _eventScrollTop = -1; // -1 = follow tail (last maxEvents lines)
    private int _lastMaxEvents;
    private int _scrollToEndY = -1;
    private int _scrollToEndX1 = -1;
    private int _scrollToEndX2 = -1;

    public void Reset()
    {
        _events.Clear();
        _lastDice = null;
        DiceSpinState = null;
        _eventScrollTop = -1;
        SetNeedsDraw();
    }

    public void ScrollEvents(int delta)
    {
        var maxTop = Math.Max(0, _events.Count - _lastMaxEvents);
        if (maxTop == 0)
        {
            _eventScrollTop = -1;
            return;
        }
        var current = _eventScrollTop < 0 ? maxTop : _eventScrollTop;
        var next = Math.Clamp(current - delta, 0, maxTop);
        var nextTop = next > maxTop || (next == maxTop && delta < 0) ? -1 : next;
        if (nextTop != _eventScrollTop)
        {
            _eventScrollTop = nextTop;
            SetNeedsDraw();
        }
    }

    protected override bool OnMouseEvent(Terminal.Gui.Input.Mouse eventArgs)
    {
        if (eventArgs.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.WheeledUp))
        {
            ScrollEvents(+1);
            return true;
        }
        if (eventArgs.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.WheeledDown))
        {
            ScrollEvents(-1);
            return true;
        }
        if (eventArgs.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked)
            && _eventScrollTop >= 0
            && eventArgs.Position is { } p
            && p.Y == _scrollToEndY
            && p.X >= _scrollToEndX1
            && p.X <= _scrollToEndX2)
        {
            _eventScrollTop = -1;
            SetNeedsDraw();
            return true;
        }
        return base.OnMouseEvent(eventArgs);
    }

    private Color _baseBackground = Color.Black;
    private int _currentPlayerPos = -1;
    private Color? _currentPlayerColor;
    private GameView? _view;

    private Color? GetTileBorderHighlight(int pos)
    {
        if (_isDimmed)
            return _highlightedPositions is not null && _highlightedPositions.TryGetValue(pos, out var c) ? c : null;
        return pos == _currentPlayerPos ? _currentPlayerColor : null;
    }
    private readonly List<string> _events = [];
    private string? _pendingActivity;
    private DateTimeOffset? _pendingExpiresAt;
    private (int D1, int D2, bool IsDouble, string Roller)? _lastDice;

    public bool HasActiveCountdown => _pendingActivity is not null && _pendingExpiresAt is not null;

    public void SetPendingActivity(string? text, DateTimeOffset? expiresAt = null)
    {
        _pendingActivity = text;
        _pendingExpiresAt = expiresAt;
        SetNeedsDraw();
    }

    public void UpdateState(GameView view, string? eventLine, (int D1, int D2, bool IsDouble, string Roller)? dice)
    {
        _view = view;
        if (eventLine is not null)
        {
            _pendingActivity = null;
            _pendingExpiresAt = null;
            _events.Add(eventLine);
            if (_events.Count > 100)
            {
                _events.RemoveAt(0);
                if (_eventScrollTop > 0)
                    _eventScrollTop--;
            }
        }
        if (dice is not null)
            _lastDice = dice;
        else if (eventLine is not null && eventLine.StartsWith("Turn ", StringComparison.Ordinal))
            _lastDice = null;

        SetNeedsDraw();
    }

    protected override bool OnDrawingContent(DrawContext? context)
    {
        BoardOrigin = (Frame.X, Frame.Y);
        var defaultAttr = GetAttributeForRole(VisualRole.Normal);
        Attribute borderAttr;
        if (_isDimmed)
        {
            var dimBg = MonopolyTheme.EffectiveDimBg;
            var dimFg = MonopolyTheme.EffectiveDimFg;
            defaultAttr = new Attribute(dimFg, dimBg);
            borderAttr = new Attribute(dimFg, dimBg);
        }
        else
        {
            if (!MonopolyTheme.Current.UseTerminalDefault)
                defaultAttr = new Attribute(MonopolyTheme.Text, MonopolyTheme.BoardBg);
            _baseBackground = defaultAttr.Background;
            borderAttr = new Attribute(
                MonopolyTheme.Border,
                MonopolyTheme.GetCardBg(defaultAttr.Background));
        }

        SetAttribute(defaultAttr);
        ClearViewport();

        if (_view is null)
        {
            SetAttribute(defaultAttr);
            Move(2, 1);
            AddStr("Waiting for game start...");
            return true;
        }

        var view = _view;
        var playerList = view.Players.Where(p => p.Type == AccountType.Player).ToList();
        var playerIndex = new Dictionary<AccountId, int>();
        for (var i = 0; i < playerList.Count; i++)
            playerIndex[playerList[i].Id] = i;

        var activePlayer = playerList.FirstOrDefault(p => p.Id == view.CurrentPlayerId && !p.IsBankrupt);
        if (activePlayer is not null && playerIndex.TryGetValue(activePlayer.Id, out var api))
        {
            _currentPlayerPos = activePlayer.Position;
            _currentPlayerColor = MonopolyTheme.GetPlayerColor(api);
        }
        else
        {
            _currentPlayerPos = -1;
            _currentPlayerColor = null;
        }

        var playersByPos = playerList
            .Where(p => !p.IsBankrupt)
            .GroupBy(p => p.Position)
            .ToDictionary(g => g.Key, g => g.ToList());

        var extraCardLines = Viewport.Height >= 56 ? 1 : 0;
        var cardHeight = 2 + extraCardLines; // header + icon/pill row + optional bottom row
        var innerStartX = CellWidth + 2;
        var innerWidth = (CellWidth + 1) * 9 - 1;

        var y = 0;

        // Top border
        var topRow = Enumerable.Range(20, 11).ToArray();
        DrawHorizontalRowBorder(y++, topRow, '┌', '┬', '┐', borderAttr);

        // Top row (positions 20..30)
        DrawTileRow(topRow, y, cardHeight, view, playersByPos, playerIndex, borderAttr, defaultAttr);
        y += cardHeight;

        // Divider below top row
        DrawHorizontalRowBorder(y++, topRow, '├', '┴', '┤', borderAttr, outerLeftMid: '┼', outerRightMid: '┼', belowLeftPos: 19, belowRightPos: 31);

        // Side rows (left: 19..11, right: 31..39)
        var innerStartY = y;
        for (var rowIdx = 0; rowIdx < 9; rowIdx++)
        {
            var leftPos = 19 - rowIdx;
            var rightPos = 31 + rowIdx;

            DrawSingleTileLines(0, y, leftPos, cardHeight, view, playersByPos, playerIndex, borderAttr, defaultAttr, drawRightBorder: true);
            DrawSingleTileLines((CellWidth + 1) * 10, y, rightPos, cardHeight, view, playersByPos, playerIndex, borderAttr, defaultAttr, drawRightBorder: true);
            y += cardHeight;

            if (rowIdx < 8)
            {
                Color? leftDivColor = null;
                Color? rightDivColor = null;
                Color? Merge(Color? a, Color? b) =>
                    a is not null && b is not null && a != b ? Color.BrightYellow : a ?? b;

                leftDivColor = Merge(GetTileBorderHighlight(leftPos), GetTileBorderHighlight(leftPos - 1));
                rightDivColor = Merge(GetTileBorderHighlight(rightPos), GetTileBorderHighlight(rightPos + 1));

                var leftUpHeavy = leftPos == _currentPlayerPos;
                var leftDownHeavy = leftPos - 1 == _currentPlayerPos;
                var leftHorizHeavy = leftUpHeavy || leftDownHeavy;
                var rightUpHeavy = rightPos == _currentPlayerPos;
                var rightDownHeavy = rightPos + 1 == _currentPlayerPos;
                var rightHorizHeavy = rightUpHeavy || rightDownHeavy;

                var highlightBg = MonopolyTheme.GetCardBg(_baseBackground);
                SetAttribute(leftDivColor is { } lc ? new Attribute(lc, highlightBg) : borderAttr);
                Move(0, y);
                AddStr(MixedJunction('├', leftUpHeavy, leftDownHeavy, false, leftHorizHeavy)
                    + new string(leftHorizHeavy ? '━' : '─', CellWidth)
                    + MixedJunction('┤', right: false, left: leftHorizHeavy, up: leftUpHeavy, down: leftDownHeavy));

                SetAttribute(rightDivColor is { } rc ? new Attribute(rc, highlightBg) : borderAttr);
                Move((CellWidth + 1) * 10, y);
                AddStr(MixedJunction('├', rightUpHeavy, rightDownHeavy, false, rightHorizHeavy)
                    + new string(rightHorizHeavy ? '━' : '─', CellWidth)
                    + MixedJunction('┤', right: false, left: rightHorizHeavy, up: rightUpHeavy, down: rightDownHeavy));
                y++;
            }
        }

        var innerEndY = y - 1;

        // Divider above bottom row
        var bottomRow = Enumerable.Range(0, 11).Reverse().ToArray();
        DrawHorizontalRowBorder(y++, bottomRow, '├', '┬', '┤', borderAttr, outerLeftMid: '┼', outerRightMid: '┼', belowLeftPos: 11, belowRightPos: 39);

        // Bottom row (positions 10..0)
        DrawTileRow(bottomRow, y, cardHeight, view, playersByPos, playerIndex, borderAttr, defaultAttr);
        y += cardHeight;

        // Bottom border
        DrawHorizontalRowBorder(y, bottomRow, '└', '┴', '┘', borderAttr);
        BoardBottomY = y;

        // Center panel content
        DrawCenterPanel(innerStartX, innerStartY, innerWidth, innerEndY - innerStartY + 1, view, playerList, defaultAttr);

        return true;
    }

    private void DrawHorizontalRowBorder(
        int y,
        int[] positions,
        char left,
        char mid,
        char right,
        Attribute borderAttr,
        char? outerLeftMid = null,
        char? outerRightMid = null,
        int? belowLeftPos = null,
        int? belowRightPos = null)
    {
        Color? TileHighlight(int pos) => GetTileBorderHighlight(pos);

        Attribute AttrFor(Color? c) => c is { } col
            ? new Attribute(col, MonopolyTheme.GetCardBg(_baseBackground))
            : borderAttr;

        Color? LeftEdgeColor() => TileHighlight(positions[0]) ?? (belowLeftPos is { } p ? TileHighlight(p) : null);
        Color? RightEdgeColor() => TileHighlight(positions[^1]) ?? (belowRightPos is { } p ? TileHighlight(p) : null);

        bool IsTileHeavy(int i) => positions[i] == _currentPlayerPos;
        bool IsSegHeavy(int i) => IsTileHeavy(i)
            || (i == 0 && belowLeftPos == _currentPlayerPos)
            || (i == positions.Length - 1 && belowRightPos == _currentPlayerPos);

        var isTopInner = mid == '┴' && belowLeftPos.HasValue;
        var leftEdgeUp = left == '└' ? IsTileHeavy(0) : left == '├' && (isTopInner ? IsTileHeavy(0) : belowLeftPos == _currentPlayerPos);
        var leftEdgeDown = left == '┌' ? IsTileHeavy(0) : left == '├' && (isTopInner ? belowLeftPos == _currentPlayerPos : IsTileHeavy(0));

        Move(0, y);
        SetAttribute(AttrFor(LeftEdgeColor()));
        AddStr(MixedJunction(left, leftEdgeUp, leftEdgeDown, false, IsSegHeavy(0)).ToString());

        static Color? MergeBorderColor(Color? a, Color? b) =>
            a is not null && b is not null && a != b ? Color.BrightYellow : a ?? b;

        for (var i = 0; i < positions.Length; i++)
        {
            var cur = i == 0 ? LeftEdgeColor() : i == positions.Length - 1 ? RightEdgeColor() : TileHighlight(positions[i]);
            var curHeavy = IsSegHeavy(i);
            SetAttribute(AttrFor(cur));
            AddStr(new string(curHeavy ? '━' : '─', CellWidth));

            if (i < positions.Length - 1)
            {
                var next = i + 1 == positions.Length - 1 ? RightEdgeColor() : TileHighlight(positions[i + 1]);
                var nextHeavy = IsSegHeavy(i + 1);
                var sep = i == 0 && outerLeftMid.HasValue ? outerLeftMid.Value
                    : i == positions.Length - 2 && outerRightMid.HasValue ? outerRightMid.Value
                    : mid;
                var sepUp = sep switch
                {
                    '┴' => IsTileHeavy(i) || IsTileHeavy(i + 1),
                    '┼' when i == 0 => isTopInner ? IsTileHeavy(0) || IsTileHeavy(1) : belowLeftPos == _currentPlayerPos,
                    '┼' => isTopInner ? IsTileHeavy(positions.Length - 1) || IsTileHeavy(positions.Length - 2) : belowRightPos == _currentPlayerPos,
                    _ => false,
                };
                var sepDown = sep switch
                {
                    '┬' => IsTileHeavy(i) || IsTileHeavy(i + 1),
                    '┼' when i == 0 => isTopInner ? belowLeftPos == _currentPlayerPos : IsTileHeavy(0) || IsTileHeavy(1),
                    '┼' => isTopInner ? belowRightPos == _currentPlayerPos : IsTileHeavy(positions.Length - 1) || IsTileHeavy(positions.Length - 2),
                    _ => false,
                };
                SetAttribute(AttrFor(MergeBorderColor(cur, next)));
                AddStr(MixedJunction(sep, sepUp, sepDown, curHeavy, nextHeavy).ToString());
            }
        }

        var last = positions.Length - 1;
        var rightEdgeUp = right == '┘' ? IsTileHeavy(last) : right == '┤' && (isTopInner ? IsTileHeavy(last) : belowRightPos == _currentPlayerPos);
        var rightEdgeDown = right == '┐' ? IsTileHeavy(last) : right == '┤' && (isTopInner ? belowRightPos == _currentPlayerPos : IsTileHeavy(last));
        SetAttribute(AttrFor(RightEdgeColor()));
        AddStr(MixedJunction(right, rightEdgeUp, rightEdgeDown, IsSegHeavy(last), false).ToString());
    }

    private static char MixedJunction(char baseChar, bool up, bool down, bool left, bool right) =>
        (baseChar, up, down, left, right) switch
        {
            ('┌', _, true, _, true) => '┏',
            ('┐', _, true, true, _) => '┓',
            ('└', true, _, _, true) => '┗',
            ('┘', true, _, true, _) => '┛',
            ('┬', _, true, true, true) => '┳',
            ('┬', _, true, true, false) => '┱',
            ('┬', _, true, false, true) => '┲',
            ('┴', true, _, true, true) => '┻',
            ('┴', true, _, true, false) => '┹',
            ('┴', true, _, false, true) => '┺',
            ('├', true, true, _, true) => '┣',
            ('├', true, false, _, true) => '┡',
            ('├', false, true, _, true) => '┢',
            ('├', true, true, _, false) => '┠',
            ('┤', true, true, true, _) => '┫',
            ('┤', true, false, true, _) => '┩',
            ('┤', false, true, true, _) => '┪',
            ('┤', true, true, false, _) => '┨',
            ('┼', true, true, true, true) => '╋',
            ('┼', true, false, true, false) => '╃',
            ('┼', true, false, false, true) => '╄',
            ('┼', false, true, true, false) => '╅',
            ('┼', false, true, false, true) => '╆',
            ('┼', true, false, true, true) => '╇',
            ('┼', false, true, true, true) => '╈',
            ('┼', true, true, true, false) => '╉',
            ('┼', true, true, false, true) => '╊',
            _ => baseChar,
        };

    private void DrawTileRow(
        int[] positions,
        int startY,
        int cardHeight,
        GameView view,
        Dictionary<int, List<AccountSnapshot>> playersByPos,
        Dictionary<AccountId, int> playerIndex,
        Attribute borderAttr,
        Attribute defaultAttr)
    {
        for (var i = 0; i < positions.Length; i++)
        {
            var x = i * (CellWidth + 1);
            int? prevPos = i > 0 ? positions[i - 1] : null;
            DrawSingleTileLines(x, startY, positions[i], cardHeight, view, playersByPos, playerIndex, borderAttr, defaultAttr, drawRightBorder: i == positions.Length - 1, leftNeighborPos: prevPos);
        }
    }

    private void DrawSingleTileLines(
        int x,
        int y,
        int pos,
        int cardHeight,
        GameView view,
        Dictionary<int, List<AccountSnapshot>> playersByPos,
        Dictionary<AccountId, int> playerIndex,
        Attribute borderAttr,
        Attribute defaultAttr,
        bool drawRightBorder,
        int? leftNeighborPos = null)
    {
        var tile = view.Tiles[pos];
        var prop = view.Properties.FirstOrDefault(p => p.Position == pos);
        var visitors = playersByPos.GetValueOrDefault(pos) ?? [];
        var rawName = pos switch
        {
            0 => $"GO +{ActiveCurrencySymbol}200",
            10 => "JAIL/Vis",
            12 => "Electric",
            20 => "FREE PRK",
            28 => "Water Wk",
            30 => "GO JAIL!",
            _ when ActiveEditionName == "UK Edition" => ShortNames.GetValueOrDefault(pos, tile.Name),
            _ => Abbreviate(tile.Name, CellWidth),
        };
        var name = CenterText(rawName, CellWidth);

        var highlightColor = GetTileBorderHighlight(pos);
        var isHighlighted = highlightColor is not null;
        var leftNeighborColor = leftNeighborPos is { } lnp ? GetTileBorderHighlight(lnp) : null;
        var isSplitEdge = highlightColor is not null && leftNeighborColor is not null && highlightColor != leftNeighborColor;
        var cardBg = MonopolyTheme.GetCardBg(_baseBackground);
        var topLeftBorderAttr = isSplitEdge
            ? new Attribute(Color.BrightYellow, cardBg)
            : (highlightColor ?? leftNeighborColor) is { } lbc ? new Attribute(lbc, cardBg) : borderAttr;
        var bottomLeftBorderAttr = topLeftBorderAttr;
        var tileBorderAttr = isHighlighted ? new Attribute(highlightColor!.Value, cardBg) : borderAttr;
        var tileTextAttr = isHighlighted
            ? new Attribute(MonopolyTheme.Text, cardBg)
            : _isDimmed ? defaultAttr : new Attribute(defaultAttr.Foreground, cardBg);

        var leftBar = pos == _currentPlayerPos || leftNeighborPos == _currentPlayerPos ? "┃" : "│";
        var rightBar = pos == _currentPlayerPos ? "┃" : "│";

        // Line 0: Header / color band
        SetAttribute(topLeftBorderAttr);
        Move(x, y);
        AddStr(leftBar);
        if ((!_isDimmed || isHighlighted) && GroupColors.TryGetValue(tile.ColorGroup, out var gc))
            SetAttribute(new Attribute(gc.Fg, gc.Bg));
        else
            SetAttribute(tileTextAttr);
        AddStr(name);
        if (drawRightBorder)
        {
            SetAttribute(tileBorderAttr);
            AddStr(rightBar);
        }

        // Line 1: Icon + owner/house summary (or visitor pills in compact mode)
        SetAttribute(cardHeight == 2 ? bottomLeftBorderAttr : topLeftBorderAttr);
        Move(x, y + 1);
        AddStr(leftBar);
        SetAttribute(tileTextAttr);

        var icon = GetTileIcon(tile, pos);
        DrawCellContent(x + 1, y + 1, icon, visitors, prop, playerIndex, tileTextAttr, showVisitors: cardHeight == 2, showOwner: cardHeight == 2);

        if (drawRightBorder)
        {
            SetAttribute(tileBorderAttr);
            Move(x + 1 + CellWidth, y + 1);
            AddStr(rightBar);
        }

        // Optional Line 2: Visitors + Owner/Houses
        if (cardHeight > 2)
        {
            SetAttribute(bottomLeftBorderAttr);
            Move(x, y + 2);
            AddStr(leftBar);
            SetAttribute(tileTextAttr);
            DrawCellContent(x + 1, y + 2, "", visitors, prop, playerIndex, tileTextAttr, showVisitors: true, showOwner: true);
            if (drawRightBorder)
            {
                SetAttribute(tileBorderAttr);
                Move(x + 1 + CellWidth, y + 2);
                AddStr(rightBar);
            }
        }
    }

    private void DrawCellContent(
        int startX,
        int y,
        string icon,
        List<AccountSnapshot> visitors,
        PropertySnapshot? prop,
        Dictionary<AccountId, int> playerIndex,
        Attribute defaultAttr,
        bool showVisitors,
        bool showOwner)
    {
        Move(startX, y);
        SetAttribute(defaultAttr);
        AddStr(new string(' ', CellWidth));

        var showIcon = !string.IsNullOrEmpty(icon) && !(showVisitors && visitors.Count >= 5);
        if (showVisitors && visitors.Count > 0)
        {
            if (showIcon)
            {
                var leftCount = icon == "?" ? Math.Min(2, visitors.Count) : Math.Min(2, (visitors.Count + 1) / 2);
                var leftX = startX;
                for (var vi = 0; vi < leftCount; vi++)
                {
                    var idx = playerIndex.GetValueOrDefault(visitors[vi].Id, 0);
                    SetAttribute(new Attribute(MonopolyTheme.GetPlayerColor(idx), defaultAttr.Background));
                    Move(leftX, y);
                    AddStr(SolidPills[idx % SolidPills.Length]);
                    leftX += 2;
                }
                var rightX = startX + 6;
                for (var vi = leftCount; vi < Math.Min(4, visitors.Count); vi++)
                {
                    var idx = playerIndex.GetValueOrDefault(visitors[vi].Id, 0);
                    SetAttribute(new Attribute(MonopolyTheme.GetPlayerColor(idx), defaultAttr.Background));
                    Move(rightX, y);
                    AddStr(SolidPills[idx % SolidPills.Length]);
                    rightX += 2;
                }
            }
            else
            {
                var cx = startX;
                foreach (var v in visitors.Take(5))
                {
                    var idx = playerIndex.GetValueOrDefault(v.Id, 0);
                    SetAttribute(new Attribute(MonopolyTheme.GetPlayerColor(idx), defaultAttr.Background));
                    Move(cx, y);
                    AddStr(SolidPills[idx % SolidPills.Length]);
                    cx += 2;
                }
            }
        }

        if (showIcon)
        {
            var iconWidth = icon == "P" ? 3 : GetDisplayWidth(icon);
            var iconX = icon == "?"
                ? startX + 5
                : icon == "P"
                    ? startX + 4
                    : startX + (CellWidth - iconWidth) / 2;
            if (icon == "P")
            {
                SetAttribute(new Attribute(Color.White, new Color(0, 80, 180)));
                Move(iconX, y);
                AddStr(" P ");
            }
            else
            {
                SetAttribute(defaultAttr);
                Move(iconX, y);
                AddStr(icon);
            }
        }

        if (showOwner && prop?.OwnerId is { } ownerId)
        {
            var idx = playerIndex.GetValueOrDefault(ownerId, 0);
            var hasRightAscii = prop.IsMortgaged || prop.Houses > 0;
            var rx = startX + CellWidth - (hasRightAscii ? 1 : 2);
            if (prop.IsMortgaged)
            {
                SetAttribute(new Attribute(Color.Gray, defaultAttr.Background));
                Move(rx, y);
                AddStr("M");
                rx -= 2;
            }
            else if (prop.Houses >= 5)
            {
                SetAttribute(new Attribute(Color.BrightRed, defaultAttr.Background));
                Move(rx - 1, y);
                AddStr("⌂1");
                rx -= 3;
            }
            else if (prop.Houses > 0)
            {
                SetAttribute(new Attribute(Color.BrightGreen, defaultAttr.Background));
                Move(rx - 1, y);
                AddStr($"⌂{prop.Houses}");
                rx -= 3;
            }

            SetAttribute(new Attribute(MonopolyTheme.GetPlayerColor(idx), defaultAttr.Background));
            Move(rx, y);
            AddStr(OutlinePills[idx % OutlinePills.Length]);
        }
    }

    private void DrawCenterPanel(
        int startX,
        int startY,
        int width,
        int height,
        GameView view,
        List<AccountSnapshot> players,
        Attribute defaultAttr)
    {
        var y = startY;
        var title = $"MONOPOLY - {ActiveEditionName} — Turn {view.TurnNumber}  [Free Parking: {ActiveCurrencySymbol}{view.FreeParkingPot}]";
        SetAttribute(new Attribute(MonopolyTheme.Gold, defaultAttr.Background));
        Move(startX + Math.Max(0, (width - title.Length) / 2), y++);
        AddStr(title);

        SetAttribute(new Attribute(Color.Gray, defaultAttr.Background));
        Move(startX + 4, y++);
        AddStr(new string('─', Math.Max(0, width - 8)));

        // Scoreboard
        ColorGroup[] scoreGroups =
        [
            ColorGroup.Brown,
            ColorGroup.LightBlue,
            ColorGroup.Pink,
            ColorGroup.Orange,
            ColorGroup.Red,
            ColorGroup.Yellow,
            ColorGroup.Green,
            ColorGroup.DarkBlue,
        ];
        string[] groupLabels = ["Brn", "LB ", "Pnk", "Org", "Red", "Yel", "Grn", "DB "];
        var groupTotals = scoreGroups.ToDictionary(
            g => g,
            g => view.Tiles.Count(t => t.ColorGroup == g));

        var totalStations = view.Tiles.Count(t => t.Type == TileType.Station);
        var totalUtils = view.Tiles.Count(t => t.Type == TileType.Utility);
        var statsX = startX + Math.Max(2, (width - 80) / 2);

        y++;
        var headerCardBg = MonopolyTheme.Current.UseTerminalDefault ? defaultAttr.Background : MonopolyTheme.StatsHeaderBg;
        var headerTextFg = MonopolyTheme.Text;
        Move(statsX - 2, y);
        SetAttribute(new Attribute(headerTextFg, headerCardBg));
        AddStr($"  {"Player",-11} {"Cash",7} {"Worth",7} {"Status",-7} ");
        for (var g = 0; g < scoreGroups.Length; g++)
        {
            var gc = GroupColors[scoreGroups[g]];
            SetAttribute(new Attribute(gc.Fg, gc.Bg));
            AddStr(groupLabels[g]);
            SetAttribute(new Attribute(headerTextFg, headerCardBg));
            AddStr(" ");
        }
        SetAttribute(new Attribute(headerTextFg, headerCardBg));
        AddStr("🚆  ⚡  ");
        SetAttribute(new Attribute(Color.BrightGreen, headerCardBg));
        AddStr(" ⌂ ");
        SetAttribute(new Attribute(Color.BrightRed, headerCardBg));
        AddStr(" ⌂ ");
        y++;

        var tableBg = MonopolyTheme.Current.UseTerminalDefault ? defaultAttr.Background : MonopolyTheme.StatsRowBg;
        var tableTextFg = MonopolyTheme.Current.UseTerminalDefault ? defaultAttr.Foreground : MonopolyTheme.Text;
        for (var i = 0; i < players.Count; i++)
        {
            var p = players[i];
            var worth = view.GetNetWorth(p);
            var status = p.IsBankrupt ? "OUT" : p.InJail ? $"@{p.Position} J{ToSuperscript(p.JailTurns)}" : $"@{p.Position}{(p.Id == view.CurrentPlayerId ? "◄" : "")}";
            var pill = SolidPills[i % SolidPills.Length];
            var pColor = MonopolyTheme.GetPlayerColor(i);
            var zebraBg = i % 2 == 0 ? tableBg : defaultAttr.Background;
            var rowAttr = p.IsBankrupt
                ? new Attribute(Color.Gray, zebraBg)
                : new Attribute(tableTextFg, zebraBg);

            Move(statsX - 2, y);
            SetAttribute(p.IsBankrupt ? rowAttr : new Attribute(pColor, zebraBg));
            var isBot = p.Name.EndsWith(" 🤖", StringComparison.Ordinal);
            var cleanName = isBot ? p.Name[..^" 🤖".Length] : p.Name;
            var displayName = LocalPlayerId.HasValue && p.Id == LocalPlayerId.Value ? $"{cleanName} (me)" : cleanName;
            AddStr($"{pill} {displayName,-9}{(isBot ? "🤖" : "  ")}");
            SetAttribute(rowAttr);
            AddStr($" {ActiveCurrencySymbol}{p.Cash,6} {ActiveCurrencySymbol}{worth,6} {status,-7} ");

            foreach (var group in scoreGroups)
            {
                var owned = p.OwnedPositions.Count(pos => view.Tiles[pos].ColorGroup == group);
                var cell = owned == 0 ? " · " : owned == groupTotals[group] ? $" {owned}★" : $" {owned} ";
                AddStr(cell + " ");
            }

            var stationsOwned = p.OwnedPositions.Count(pos => view.Tiles[pos].Type == TileType.Station);
            AddStr((stationsOwned == 0 ? " · " : stationsOwned == totalStations ? $" {stationsOwned}★" : $" {stationsOwned} ") + " ");

            var utilsOwned = p.OwnedPositions.Count(pos => view.Tiles[pos].Type == TileType.Utility);
            AddStr((utilsOwned == 0 ? " · " : utilsOwned == totalUtils ? $" {utilsOwned}★" : $" {utilsOwned} ") + " ");

            var housesOwned = p.OwnedPositions.Sum(pos =>
            {
                var h = view.Properties.FirstOrDefault(pr => pr.Position == pos)?.Houses ?? 0;
                return h >= 5 ? 0 : h;
            });
            var hotelsOwned = p.OwnedPositions.Count(pos =>
                (view.Properties.FirstOrDefault(pr => pr.Position == pos)?.Houses ?? 0) >= 5);

            AddStr($"{housesOwned,2} {hotelsOwned,2}");
            y++;
        }

        var bank = view.Players.FirstOrDefault(p => p.Type == AccountType.Bank);
        var bankCash = bank is not null
            ? bank.Cash
            : 20580 - players.Sum(p => p.Cash) - view.FreeParkingPot;

        SetAttribute(new Attribute(Color.Gray, players.Count % 2 == 0 ? tableBg : defaultAttr.Background));
        Move(statsX - 2, y);
        AddStr($"  {"Bank",-11} {ActiveCurrencySymbol}{bankCash,6} {"",7} {"",-7} ");
        foreach (var group in scoreGroups)
        {
            var unowned = view.Tiles.Count(t =>
                t.ColorGroup == group &&
                view.Properties.FirstOrDefault(pr => pr.Position == t.Position)?.OwnerId is null);
            AddStr((unowned == 0 ? " · " : $" {unowned} ") + " ");
        }
        var unownedStations = view.Tiles.Count(t =>
            t.Type == TileType.Station &&
            view.Properties.FirstOrDefault(pr => pr.Position == t.Position)?.OwnerId is null);
        AddStr((unownedStations == 0 ? " · " : $" {unownedStations} ") + " ");
        var unownedUtils = view.Tiles.Count(t =>
            t.Type == TileType.Utility &&
            view.Properties.FirstOrDefault(pr => pr.Position == t.Position)?.OwnerId is null);
        AddStr((unownedUtils == 0 ? " · " : $" {unownedUtils} ") + " ");
        AddStr($"{view.AvailableHouses,2} {view.AvailableHotels,2}");
        y++;
        StatsTableBottomY = y;

        y++;

        // Dice box on the right side
        if (_lastDice is { } dice)
        {
            var diceX = startX + width - 22;
            var diceY = y;
            var diceLines = DiceSpinState is { } spin
                ? BuildSpinningDiceLines(spin.D1, spin.D2, dice.Roller, dice.IsDouble)
                : BuildDiceLines(dice.D1, dice.D2, dice.Roller, dice.IsDouble);
            var bg = defaultAttr.Background;
            var labelAttr = new Attribute(MonopolyTheme.Text, bg);
            var restAttr = new Attribute(MonopolyTheme.DicePipFg, MonopolyTheme.DiceFaceBg);
            var lightAttr = new Attribute(MonopolyTheme.DicePipFg, MonopolyTheme.DiceHighlightBg);
            var darkAttr = new Attribute(MonopolyTheme.DicePipFg, MonopolyTheme.DiceShadowBg);
            var seamAttr = new Attribute(MonopolyTheme.DiceSeamFg, MonopolyTheme.DiceHighlightBg);

            // Label row
            SetAttribute(labelAttr);
            Move(diceX, diceY);
            AddStr(diceLines[0]);

            if (DiceSpinState is { } spinState)
            {
                // 5 die rows, drawn per-die so each die shades independently
                for (var r = 0; r < 5 && diceY + 1 + r < startY + height - 2; r++)
                {
                    var line = diceLines[1 + r];
                    DrawShadedDieRow(diceX, diceY + 1 + r, line[..9], r, spinState.D1, lightAttr, darkAttr, seamAttr);
                    SetAttribute(labelAttr);
                    Move(diceX + 9, diceY + 1 + r);
                    AddStr(" ");
                    DrawShadedDieRow(diceX + 10, diceY + 1 + r, line[10..], r, spinState.D2, lightAttr, darkAttr, seamAttr);
                }
            }
            else
            {
                for (var r = 0; r < 5 && diceY + 1 + r < startY + height - 2; r++)
                {
                    var line = diceLines[1 + r];
                    SetAttribute(restAttr);
                    Move(diceX, diceY + 1 + r);
                    AddStr(line[..9]);
                    SetAttribute(labelAttr);
                    AddStr(" ");
                    SetAttribute(restAttr);
                    AddStr(line[10..]);
                }
            }
        }

        // Recent events
        var maxEvents = Math.Max(0, (startY + height - 2) - y - 1);
        _lastMaxEvents = maxEvents;
        var hasPending = !string.IsNullOrEmpty(_pendingActivity) && maxEvents > 0;
        var maxStaticEvents = hasPending ? Math.Max(0, maxEvents - 1) : maxEvents;
        var maxTop = Math.Max(0, _events.Count - maxStaticEvents);
        if (_eventScrollTop > maxTop)
            _eventScrollTop = -1;
        SetAttribute(new Attribute(Color.Gray, defaultAttr.Background));
        Move(startX + 2, y++);
        AddStr(_eventScrollTop >= 0 ? "Recent events (scrolled):" : "Recent events:");
        var startIdx = _eventScrollTop < 0 ? maxTop : _eventScrollTop;
        var recent = _events.Skip(startIdx).Take(maxStaticEvents).ToList();
        var evWidth = Math.Max(10, width - 28);
        var localPlayerName = LocalPlayerId.HasValue
            ? _view?.Players.FirstOrDefault(p => p.Id == LocalPlayerId.Value)?.Name
            : null;
        if (localPlayerName is not null && localPlayerName.EndsWith(" 🤖", StringComparison.Ordinal))
            localPlayerName = localPlayerName[..^" 🤖".Length];
        foreach (var line in recent)
        {
            var trimmed = line.Length > evWidth ? line[..(evWidth - 1)] + "…" : line;
            var affectsMyLedger = !string.IsNullOrEmpty(localPlayerName)
                && line.Contains(ActiveCurrencySymbol, StringComparison.Ordinal)
                && line.Contains(localPlayerName, StringComparison.Ordinal);
            SetAttribute(affectsMyLedger
                ? new Attribute(MonopolyTheme.Gold, defaultAttr.Background)
                : defaultAttr);
            Move(startX + 4, y++);
            AddStr($"• {trimmed}");
        }
        if (hasPending)
        {
            var suffix = _pendingExpiresAt is { } exp
                ? $" ({Math.Max(0, (int)Math.Ceiling((exp - DateTimeOffset.UtcNow).TotalSeconds))}s)"
                : "";
            var live = $"{_pendingActivity}{suffix}";
            var trimmed = live.Length > evWidth ? live[..(evWidth - 1)] + "…" : live;
            SetAttribute(new Attribute(Color.BrightCyan, defaultAttr.Background));
            Move(startX + 4, y++);
            AddStr($"• {trimmed}");
        }

        // Legend pinned near bottom of center panel
        if (_eventScrollTop >= 0)
        {
            var hint = "[scroll to end]";
            var hx = startX + 4;
            var hy = startY + height - 2;
            SetAttribute(new Attribute(Color.BrightCyan, defaultAttr.Background));
            Move(hx, hy);
            AddStr(hint);
            _scrollToEndY = hy;
            _scrollToEndX1 = hx;
            _scrollToEndX2 = hx + hint.Length - 1;
        }
        else
        {
            _scrollToEndY = -1;
        }

        var legend = "❶ Visitor   ① Owner   ⌂1-4 Houses   ⌂1 Hotel   M Mortgaged";
        SetAttribute(new Attribute(Color.Gray, defaultAttr.Background));
        Move(startX + Math.Max(0, (width - legend.Length) / 2), startY + height - 1);
        AddStr(legend);
    }

    private static string[] BuildDiceLines(int d1, int d2, string roller, bool isDouble)
    {
        var label = $"{roller} rolled {d1 + d2}{(isDouble ? "!" : "")}";
        var left = DieFace(d1);
        var right = DieFace(d2);
        return
        [
            CenterText(label, 19),
            "╭───────╮ ╭───────╮",
            $"│ {left[0]} │ │ {right[0]} │",
            $"│ {left[1]} │ │ {right[1]} │",
            $"│ {left[2]} │ │ {right[2]} │",
            "╰───────╯ ╰───────╯",
        ];
    }

    private void DrawShadedDieRow(
        int x,
        int y,
        string row,
        int rowIdx,
        DieSpinFrame frame,
        Attribute lightAttr,
        Attribute darkAttr,
        Attribute seamAttr)
    {
        var maxSplit = frame.Axis == DiceSpinAxis.Vertical ? 7 : 10;
        if (frame.Split <= 0 || frame.Split >= maxSplit)
        {
            SetAttribute(new Attribute(MonopolyTheme.DicePipFg, MonopolyTheme.DiceFaceBg));
            Move(x, y);
            AddStr(row);
            return;
        }

        // Smoothly interpolate lighting across the quarter-turn:
        // left/top face brightens from FaceBg -> HighlightBg;
        // right/bottom face brightens from ShadowBg -> FaceBg.
        var t = (double)frame.Split / maxSplit;
        var smoothLight = new Attribute(MonopolyTheme.DicePipFg, LerpColor(MonopolyTheme.DiceFaceBg, MonopolyTheme.DiceHighlightBg, t));
        var smoothDark = new Attribute(MonopolyTheme.DicePipFg, LerpColor(MonopolyTheme.DiceShadowBg, MonopolyTheme.DiceFaceBg, t));
        var smoothSeam = new Attribute(MonopolyTheme.DiceSeamFg, LerpColor(MonopolyTheme.DiceFaceBg, MonopolyTheme.DiceHighlightBg, t));

        if (frame.Axis == DiceSpinAxis.Horizontal)
        {
            var pos = frame.Reverse ? 10 - frame.Split : frame.Split;
            var seamRow = 1 + (pos - 1) / 3;
            var attr = rowIdx < seamRow ? smoothLight : rowIdx > seamRow ? smoothDark : smoothSeam;
            SetAttribute(attr);
            Move(x, y);
            AddStr(row);
            return;
        }

        // Vertical axis: left side is lighter, seam is border, right side is darker.
        var leftW = frame.Reverse ? frame.Split : 6 - frame.Split;
        var seamCol = 1 + leftW;
        var glint = t is >= 0.25 and <= 0.75 && rowIdx == 0;
        if (glint && seamCol > 0)
        {
            SetAttribute(new Attribute(MonopolyTheme.Text, LerpColor(MonopolyTheme.DiceHighlightBg, MonopolyTheme.DiceSeamFg, 0.35)));
            Move(x, y);
            AddStr(row[..1]);
            SetAttribute(smoothLight);
            AddStr(row[1..seamCol]);
        }
        else
        {
            SetAttribute(smoothLight);
            Move(x, y);
            AddStr(row[..seamCol]);
        }
        SetAttribute(smoothSeam);
        AddStr(row[seamCol..(seamCol + 1)]);
        SetAttribute(smoothDark);
        AddStr(row[(seamCol + 1)..]);
    }

    private static Color LerpColor(Color from, Color to, double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        var r = (byte)Math.Round(from.R + (to.R - from.R) * t);
        var g = (byte)Math.Round(from.G + (to.G - from.G) * t);
        var b = (byte)Math.Round(from.B + (to.B - from.B) * t);
        return new Color(r, g, b);
    }

    public static string[] BuildSpinningDiceLines(DieSpinFrame frame1, DieSpinFrame frame2, string roller, bool isDouble)
    {
        var label = $"{roller} rolled...";
        var d1 = RenderSpinningDie(frame1);
        var d2 = RenderSpinningDie(frame2);
        return
        [
            CenterText(label, 19),
            $"{d1[0]} {d2[0]}",
            $"{d1[1]} {d2[1]}",
            $"{d1[2]} {d2[2]}",
            $"{d1[3]} {d2[3]}",
            $"{d1[4]} {d2[4]}",
        ];
    }

    private static string[] RenderSpinningDie(DieSpinFrame frame)
    {
        var maxSplit = frame.Axis == DiceSpinAxis.Vertical ? 7 : 10;
        if (frame.Split <= 0)
        {
            var f = DieFace(frame.From);
            return ["╭───────╮", $"│ {f[0]} │", $"│ {f[1]} │", $"│ {f[2]} │", "╰───────╯"];
        }
        if (frame.Split >= maxSplit)
        {
            var t = DieFace(frame.To);
            return ["╭───────╮", $"│ {t[0]} │", $"│ {t[1]} │", $"│ {t[2]} │", "╰───────╯"];
        }

        var fromFace = DieFace(frame.From);
        var toFace = DieFace(frame.To);

        if (frame.Axis == DiceSpinAxis.Horizontal)
        {
            // 9 sub-cell seam steps across 3 interior rows (rows 1..3), 3 heights per row: ▔, ─, ▁.
            var pos = frame.Reverse ? 10 - frame.Split : frame.Split; // 1..9
            var seamRow = 1 + (pos - 1) / 3; // 1..3
            var sub = (pos - 1) % 3;         // 0=top (▔), 1=mid (─), 2=bot (▁)
            var seamLine = sub switch
            {
                0 => "│▔▔▔▔▔▔▔│",
                1 => "├───────┤",
                _ => "│▁▁▁▁▁▁▁│",
            };

            var topFace = frame.Reverse ? fromFace : toFace;
            var botFace = frame.Reverse ? toFace : fromFace;
            var rows = new string[5];
            rows[0] = "╭───────╮";
            rows[4] = "╰───────╯";
            rows[seamRow] = seamLine;
            for (var r = 1; r <= 3; r++)
            {
                if (r == seamRow) continue;
                var face = r < seamRow ? topFace : botFace;
                var rowText = r == seamRow - 1 || r == seamRow + 1 || seamRow == 2
                    ? CompressVerticalFace(face)
                    : face[r - 1];
                rows[r] = $"│ {rowText} │";
            }
            return rows;
        }

        // Vertical axis: interior has 7 cols: [leftW][seam '│'][rightW], where leftW + 1 + rightW == 7.
        var leftFace = frame.Reverse ? toFace : fromFace;
        var rightFace = frame.Reverse ? fromFace : toFace;
        var leftW = frame.Reverse ? frame.Split : 6 - frame.Split;
        var rightW = frame.Reverse ? 6 - frame.Split : frame.Split;

        return
        [
            $"╭{new string('─', leftW)}┬{new string('─', rightW)}╮",
            $"│{CompressFaceRow(leftFace[0], leftW, isLeftSide: true)}│{CompressFaceRow(rightFace[0], rightW, isLeftSide: false)}│",
            $"│{CompressFaceRow(leftFace[1], leftW, isLeftSide: true)}│{CompressFaceRow(rightFace[1], rightW, isLeftSide: false)}│",
            $"│{CompressFaceRow(leftFace[2], leftW, isLeftSide: true)}│{CompressFaceRow(rightFace[2], rightW, isLeftSide: false)}│",
            $"╰{new string('─', leftW)}┴{new string('─', rightW)}╯",
        ];
    }

    private static string CompressVerticalFace(string[] face, char glyph = '⬬')
    {
        var chars = new char[5];
        for (var c = 0; c < 5; c++)
        {
            var hasPip = face[0][c] != ' ' || face[1][c] != ' ' || face[2][c] != ' ';
            chars[c] = hasPip ? glyph : ' ';
        }
        return new string(chars);
    }

    private static string CompressFaceRow(string row, int width, bool isLeftSide)
    {
        if (width <= 0) return "";
        if (width >= 5) return CenterText(row, width);

        var chars = new char[width];
        for (var col = 0; col < width; col++)
        {
            var start = col * row.Length / width;
            var end = Math.Max(start + 1, (col + 1) * row.Length / width);
            var hasPip = false;
            for (var i = start; i < end && i < row.Length; i++)
            {
                if (row[i] != ' ')
                {
                    hasPip = true;
                    break;
                }
            }
            if (!hasPip)
            {
                chars[col] = ' ';
                continue;
            }
            var atSeam = isLeftSide ? col == width - 1 : col == 0;
            chars[col] = width <= 2
                ? '⬮'
                : atSeam ? (isLeftSide ? '◗' : '◖') : '•';
        }
        return new string(chars);
    }

    private static string[] DieFace(int value) => value switch
    {
        1 => ["     ", "  ●  ", "     "],
        2 => ["●    ", "     ", "    ●"],
        3 => ["●    ", "  ●  ", "    ●"],
        4 => ["●   ●", "     ", "●   ●"],
        5 => ["●   ●", "  ●  ", "●   ●"],
        6 => ["●   ●", "●   ●", "●   ●"],
        _ => ["     ", "     ", "     "],
    };

    private static string GetTileIcon(Tile tile, int pos) => pos switch
    {
        0 => "🏁",
        10 => "🔒",
        20 => "P",
        30 => "👮",
        _ => tile.Type switch
        {
            TileType.Station => "🚆",
            TileType.Utility => pos == 12 ? "⚡" : "💧",
            TileType.Chance => "?",
            TileType.CommunityChest => "📦",
            TileType.Tax => $"{ActiveCurrencySymbol}{tile.TaxAmount}",
            _ => "",
        },
    };

    private static string ToSuperscript(int n) => n switch
    {
        0 => "⁰",
        1 => "¹",
        2 => "²",
        3 => "³",
        _ => n.ToString(),
    };

    private static int GetDisplayWidth(string text)
    {
        var w = 0;
        foreach (var rune in text.EnumerateRunes())
            w += rune.Value > 0x2000 ? 2 : 1;
        return w;
    }

    private static string Abbreviate(string text, int maxWidth)
    {
        if (text.Length <= maxWidth)
            return text;

        var chars = text.ToCharArray();
        var keep = new bool[chars.Length];
        Array.Fill(keep, true);
        var len = chars.Length;

        for (var i = chars.Length - 1; i > 0 && len > maxWidth; i--)
        {
            var isWordStart = chars[i - 1] is ' ' or '-' or '.';
            if (!isWordStart && "aeiouAEIOU".Contains(chars[i]))
            {
                keep[i] = false;
                len--;
            }
        }

        var sb = new System.Text.StringBuilder(len);
        for (var i = 0; i < chars.Length; i++)
        {
            if (keep[i])
                sb.Append(chars[i]);
        }

        var result = sb.ToString();
        return result.Length <= maxWidth ? result : result[..maxWidth];
    }

    private static string CenterText(string text, int width)
    {
        if (text.Length >= width)
            return text[..width];
        var left = (width - text.Length) / 2;
        return new string(' ', left) + text + new string(' ', width - text.Length - left);
    }
}
