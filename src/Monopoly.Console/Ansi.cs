namespace Monopoly.ConsoleApp;

/// <summary>
/// Readable ANSI escape sequences for cursor movement, screen clearing, and terminal colors.
/// </summary>
internal static class Ansi
{
    public const string Reset = "\x1b[0m";
    public const string Reverse = "\x1b[7m";
    public const string Home = "\x1b[H";
    public const string ClearScreen = "\x1b[2J\x1b[H";
    public const string ClearToEnd = "\x1b[J";

    // Standard bright foreground colors
    public const string BrightRed = "\x1b[91m";
    public const string BrightGreen = "\x1b[92m";
    public const string BrightYellow = "\x1b[93m";
    public const string BrightBlue = "\x1b[94m";
    public const string BrightMagenta = "\x1b[95m";
    public const string BrightCyan = "\x1b[96m";
    public const string BrightWhite = "\x1b[97m";
    public const string Gray = "\x1b[90m";

    /// <summary>Moves the cursor up <paramref name="lines"/> rows.</summary>
    public static string CursorUp(int lines) => $"\x1b[{lines}A";

    /// <summary>Moves the cursor up <paramref name="lines"/> rows and returns to column 0.</summary>
    public static string CursorUpLineStart(int lines) => $"\x1b[{lines}A\r";

    /// <summary>Moves the cursor up <paramref name="lines"/> rows, returns to column 0, and clears to end of screen.</summary>
    public static string ClearLinesUp(int lines) => $"\x1b[{lines}A\r\x1b[J";

    /// <summary>Sets a 256-color foreground.</summary>
    public static string Fg256(int color) => $"\x1b[38;5;{color}m";

    /// <summary>Sets a 256-color background.</summary>
    public static string Bg256(int color) => $"\x1b[48;5;{color}m";

    /// <summary>Highlights a keyboard navigation key label.</summary>
    public static string Key(string key) => $"{BrightCyan}{key}{Reset}";
}
