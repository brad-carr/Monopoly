using Terminal.Gui.Drawing;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

/// <summary>
/// ListView subclass that renders system notices in muted italics and sender prefixes in the accent color.
/// </summary>
public sealed class ChatListView : ListView
{
    private readonly Color _bg = Color.Black;

    protected override bool OnDrawingContent(DrawContext? context)
    {
        var items = Source?.ToList();
        var vp = Viewport;
        SetAttribute(new Terminal.Gui.Drawing.Attribute(Color.White, _bg));
        for (var row = 0; row < vp.Height; row++)
        {
            Move(0, row);
            AddStr(new string(' ', vp.Width));
        }
        if (items is null || items.Count == 0)
            return true;

        var startIdx = Math.Max(0, items.Count - vp.Height);
        for (var row = 0; row < vp.Height && startIdx + row < items.Count; row++)
        {
            var line = items[startIdx + row]?.ToString() ?? "";
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("* ", StringComparison.Ordinal) ||
                trimmed == "new messages appear here...")
            {
                var truncated = Truncate(line, vp.Width);
                var q1 = truncated.IndexOf('\'');
                var q2 = q1 >= 0 ? truncated.IndexOf('\'', q1 + 1) : -1;
                if (q1 >= 0 && q2 > q1)
                {
                    Move(0, row);
                    SetAttribute(new Terminal.Gui.Drawing.Attribute(Color.Gray, _bg, TextStyle.Italic));
                    AddStr(truncated[..q1]);
                    SetAttribute(new Terminal.Gui.Drawing.Attribute(Color.BrightCyan, _bg, TextStyle.Italic));
                    AddStr(truncated[q1..(q2 + 1)]);
                    SetAttribute(new Terminal.Gui.Drawing.Attribute(Color.Gray, _bg, TextStyle.Italic));
                    AddStr(truncated[(q2 + 1)..]);
                }
                else
                {
                    SetAttribute(new Terminal.Gui.Drawing.Attribute(Color.Gray, _bg, TextStyle.Italic));
                    Move(0, row);
                    AddStr(truncated);
                }
                continue;
            }

            var colonIdx = line.IndexOf(": ", StringComparison.Ordinal);
            if (colonIdx > 0)
            {
                var leading = line.Length - trimmed.Length;
                var prefix = line[..(colonIdx + 1)];
                var rest = line[(colonIdx + 1)..];
                if (leading > 0)
                {
                    SetAttribute(new Terminal.Gui.Drawing.Attribute(Color.White, _bg));
                    Move(0, row);
                    AddStr(prefix[..leading]);
                    prefix = prefix[leading..];
                }
                SetAttribute(new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Gold, _bg));
                Move(leading, row);
                AddStr(prefix);
                SetAttribute(new Terminal.Gui.Drawing.Attribute(Color.White, _bg));
                var maxRest = Math.Max(0, vp.Width - leading - prefix.Length);
                AddStr(Truncate(rest, maxRest));
            }
            else
            {
                SetAttribute(new Terminal.Gui.Drawing.Attribute(Color.White, _bg));
                Move(0, row);
                AddStr(Truncate(line, vp.Width));
            }
        }
        return true;
    }

    private static string Truncate(string text, int maxWidth) =>
        maxWidth <= 0 ? "" :
        text.Length <= maxWidth ? text :
        maxWidth == 1 ? "…" :
        text[..(maxWidth - 1)] + "…";
}
