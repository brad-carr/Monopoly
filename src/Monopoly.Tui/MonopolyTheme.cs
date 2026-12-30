using Terminal.Gui.Drawing;

namespace Monopoly.Tui;

public sealed record MonopolyThemeProfile(
    string Name,
    bool UseTerminalDefault,
    Color BoardBg,
    Color CardBg,
    Color TerminalBg,
    Color DialogBg,
    Color DimBg,
    Color TurnBarBg,
    Color Border,
    Color BorderHeavy,
    Color Text,
    Color Muted,
    Color Gold,
    Color Gain,
    Color Loss,
    Color SelectionBg,
    Color SelectionFg)
{
    public Scheme? CreateDialogScheme() => UseTerminalDefault
        ? null
        : new Scheme
        {
            Normal = new Terminal.Gui.Drawing.Attribute(Text, DialogBg),
            Focus = new Terminal.Gui.Drawing.Attribute(SelectionFg, SelectionBg),
            HotNormal = new Terminal.Gui.Drawing.Attribute(Gold, DialogBg),
            HotFocus = new Terminal.Gui.Drawing.Attribute(SelectionFg, Gold),
            Disabled = new Terminal.Gui.Drawing.Attribute(Muted, DialogBg),
        };

    public void ApplyToTerminal()
    {
        if (UseTerminalDefault)
            Console.Write("\x1b]111\x07");
        else
            Console.Write($"\x1b]11;#{TerminalBg.R:X2}{TerminalBg.G:X2}{TerminalBg.B:X2}\x07");
        Console.Out.Flush();
    }
}

/// <summary>
/// Pluggable color palettes for the Monopoly TUI.
/// </summary>
public static class MonopolyTheme
{
    public static readonly MonopolyThemeProfile ClassicSage = new(
        Name: "Classic Sage",
        UseTerminalDefault: false,
        BoardBg: new(0x1A, 0x2E, 0x22),      // Deep Sage
        CardBg: new(0x20, 0x37, 0x29),       // Perimeter Card Sage
        TerminalBg: new(0x12, 0x20, 0x18),   // Darker Felt Mat
        DialogBg: new(0x13, 0x23, 0x19),     // Darker Pine
        DimBg: new(0x0F, 0x1A, 0x13),        // Muted Forest
        TurnBarBg: new(0x24, 0x3B, 0x2E),    // Slate Pine
        Border: new(0x6D, 0x94, 0x7D),       // Lighter Sage Rule
        BorderHeavy: new(0xCD, 0xE6, 0xD0),  // Official Mint
        Text: new(0xF2, 0xF5, 0xF0),         // Soft Cream
        Muted: new(0x9F, 0xB3, 0xA6),        // Dusty Sage
        Gold: new(0xFF, 0xD7, 0x00),         // Bright Gold
        Gain: new(0x7E, 0xD9, 0x9A),         // Mint Green
        Loss: new(0xE0, 0x52, 0x52),         // Deed Red
        SelectionBg: new(0xCD, 0xE6, 0xD0),  // Pale Mint
        SelectionFg: new(0x13, 0x23, 0x19)); // Deep Pine

    public static readonly MonopolyThemeProfile MidnightSlate = new(
        Name: "Midnight Slate",
        UseTerminalDefault: false,
        BoardBg: new(0x16, 0x1B, 0x22),
        CardBg: new(0x1C, 0x22, 0x2B),
        TerminalBg: new(0x0D, 0x11, 0x17),
        DialogBg: new(0x0D, 0x11, 0x17),
        DimBg: new(0x09, 0x0C, 0x10),
        TurnBarBg: new(0x21, 0x26, 0x2D),
        Border: new(0x48, 0x4F, 0x58),
        BorderHeavy: new(0x79, 0xC0, 0xFF),
        Text: new(0xE6, 0xED, 0xF3),
        Muted: new(0x8B, 0x94, 0x9E),
        Gold: new(0xF2, 0xCC, 0x60),
        Gain: new(0x56, 0xD3, 0x64),
        Loss: new(0xF8, 0x51, 0x49),
        SelectionBg: new(0x79, 0xC0, 0xFF),
        SelectionFg: new(0x0D, 0x11, 0x17));

    public static readonly MonopolyThemeProfile TerminalDefault = new(
        Name: "Terminal Default",
        UseTerminalDefault: true,
        BoardBg: Color.Black,
        CardBg: Color.Black,
        TerminalBg: Color.Black,
        DialogBg: Color.Black,
        DimBg: Color.Black,
        TurnBarBg: Color.DarkGray,
        Border: Color.Gray,
        BorderHeavy: Color.White,
        Text: Color.White,
        Muted: Color.Gray,
        Gold: Color.BrightYellow,
        Gain: Color.BrightGreen,
        Loss: Color.BrightRed,
        SelectionBg: Color.Gray,
        SelectionFg: Color.Black);

    public static readonly MonopolyThemeProfile ClassicMint = new(
        Name: "Classic Mint",
        UseTerminalDefault: false,
        BoardBg: new(0x9E, 0xC4, 0xA4),      // Sage-Mint Interior
        CardBg: new(0xCB, 0xE2, 0xCE),       // Light Mint Perimeter Cards
        TerminalBg: new(0x46, 0x66, 0x4C),   // Deep Sage Felt Mat
        DialogBg: new(0xCB, 0xE2, 0xCE),     // Soft Mint Cream
        DimBg: new(0x82, 0xA6, 0x88),        // Muted Sage
        TurnBarBg: new(0x1A, 0x2E, 0x22),    // Deep Sage
        Border: new(0x52, 0x70, 0x58),       // Classic Rule Green
        BorderHeavy: new(0x1A, 0x2E, 0x22),  // Deep Pine
        Text: new(0x16, 0x26, 0x1C),         // Dark Pine Ink
        Muted: new(0x2D, 0x42, 0x34),        // Deep Forest Slate
        Gold: new(0x7A, 0x4E, 0x00),         // Rich Dark Bronze/Gold
        Gain: new(0x00, 0x6B, 0x3C),         // Deep Money Green
        Loss: new(0xB2, 0x22, 0x22),         // Firebrick Red
        SelectionBg: new(0x1A, 0x2E, 0x22),  // Deep Sage
        SelectionFg: new(0xE8, 0xF4, 0xEA)); // Soft Mint Cream

    public static readonly IReadOnlyList<MonopolyThemeProfile> All =
    [
        ClassicSage,
        ClassicMint,
        MidnightSlate,
        TerminalDefault,
    ];

    public static MonopolyThemeProfile Current { get; private set; } = ClassicSage;

    public static Color BoardBg => Current.BoardBg;
    public static Color CardBg => Current.CardBg;
    public static Color TerminalBg => Current.TerminalBg;
    public static Color DialogBg => Current.DialogBg;
    public static Color DimBg => Current.DimBg;
    public static Color TurnBarBg => Current.TurnBarBg;
    public static Color Border => Current.Border;
    public static Color BorderHeavy => Current.BorderHeavy;
    public static Color Text => Current.Text;
    public static Color Muted => Current.Muted;
    public static Color Gold => Current.Gold;
    public static Color Gain => Current.Gain;
    public static Color Loss => Current.Loss;
    public static Color SelectionBg => Current.SelectionBg;
    public static Color SelectionFg => Current.SelectionFg;

    public static Color StatsHeaderBg => Current.TerminalBg;
    public static Color StatsRowBg => Current.CardBg;
    public static Color StatsAltRowBg => Current.BoardBg;

    public static Color EffectiveDimFg => Current.UseTerminalDefault ? Color.DarkGray : Current.Muted;
    public static Color EffectiveDimBg => Current.UseTerminalDefault ? new Color(18, 18, 28) : Current.DimBg;
    public static Color EffectiveTerminalBg => Current.UseTerminalDefault ? Color.Black : Current.TerminalBg;
    public static Color ActionBarBg => Current.UseTerminalDefault ? new Color(49, 50, 68) : Current.BoardBg;
    public static Color ActionBarBadgeBg => Current.UseTerminalDefault ? new Color(0, 120, 180) : Current.SelectionBg;
    public static Color ActionBarBadgeFg => Current.UseTerminalDefault ? Color.White : Current.SelectionFg;
    public static Color ActionBarKeyFg => Current.UseTerminalDefault ? Color.BrightCyan : Current.Gold;
    public static Color GetCardBg(Color fallback) => Current.UseTerminalDefault ? fallback : Current.CardBg;

    public static Color DiceFaceBg => new(0xA8, 0x22, 0x22);
    public static Color DiceHighlightBg => new(0xC8, 0x32, 0x32);
    public static Color DiceShadowBg => new(0x5E, 0x12, 0x12);
    public static Color DicePipFg => new(0xFA, 0xF5, 0xF0);
    public static Color DiceSeamFg => new(0xFF, 0xB8, 0xB8);

    private static readonly Color[] DarkBgPlayerColors =
    [
        Color.BrightCyan,
        Color.BrightYellow,
        Color.BrightMagenta,
        Color.BrightGreen,
        Color.BrightRed,
        Color.BrightBlue,
    ];

    private static readonly Color[] LightBgPlayerColors =
    [
        new(0x00, 0x66, 0x80), // Deep Teal
        new(0x7A, 0x4E, 0x00), // Dark Amber
        new(0x8B, 0x00, 0x8B), // Dark Magenta
        new(0x00, 0x64, 0x00), // Forest Green
        new(0xB2, 0x22, 0x22), // Firebrick Red
        new(0x00, 0x00, 0x8B), // Park Lane Blue
    ];

    public static Color GetPlayerColor(int index)
    {
        var bg = Current.BoardBg;
        var lum = 0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B;
        var palette = !Current.UseTerminalDefault && lum >= 128 ? LightBgPlayerColors : DarkBgPlayerColors;
        return palette[Math.Abs(index) % palette.Length];
    }

    public static MonopolyThemeProfile GetByName(string? name) =>
        All.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) ?? ClassicSage;

    public static void SetCurrent(string? name) => Current = GetByName(name);

    public static void ResetTerminal()
    {
        Console.Write("\x1b]111\x07");
        Console.Out.Flush();
    }

    public static Scheme? CreateDialogScheme() => Current.CreateDialogScheme();
}
