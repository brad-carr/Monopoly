namespace Monopoly.ConsoleApp;

internal enum StepOutcome
{
    Next,
    Back,
    Cancel,
    Complete
}

internal sealed class WorkflowNode(string name, Func<int> run, Action<int>? clear = null)
{
    public string Name { get; } = name;
    public Func<int> Run { get; } = run;
    public Action<int> Clear { get; } = clear ?? (top =>
    {
        if (!Console.IsInputRedirected)
        {
            Console.SetCursorPosition(0, top);
            Console.Write(Ansi.ClearToEnd);
        }
    });
    public int StartTop { get; set; }
    public int LinesRendered { get; set; }
}

/// <summary>
/// Linked-list driven console workflow where each step tracks the number of lines it rendered
/// so navigating backward clears from the previous step's start onward.
/// </summary>
internal sealed class ConsoleWorkflow
{
    private readonly LinkedList<WorkflowNode> _steps = new();

    public static string FormatBreadcrumbs(IReadOnlyList<string> trail)
    {
        if (trail.Count == 0)
            return string.Empty;

        const char arrow = '\uE0B0';
        const int activeBg = 31; // teal/blue for current step
        int[] inactiveBgs = [238, 240];

        var sb = new System.Text.StringBuilder();
        var prevBg = 0;

        for (var i = 0; i < trail.Count; i++)
        {
            var isLast = i == trail.Count - 1;
            var bg = i % 2 == 0 ? activeBg : inactiveBgs[0];
            var fg = isLast ? 231 : 252; // bright white on active, light grey on completed

            if (i == 0)
            {
                // Reverse video swaps the terminal's true background into the left-edge triangle
                sb.Append(Ansi.Reverse).Append(Ansi.Fg256(bg)).Append(arrow).Append(Ansi.Reset);
            }
            else
            {
                sb.Append(Ansi.Fg256(prevBg)).Append(Ansi.Bg256(bg)).Append(arrow);
            }

            sb.Append(Ansi.Fg256(fg)).Append(Ansi.Bg256(bg)).Append(' ').Append(trail[i]).Append(' ');
            prevBg = bg;
        }

        sb.Append(Ansi.Reset).Append(Ansi.Fg256(prevBg)).Append(arrow).Append(Ansi.Reset);
        return sb.ToString();
    }

    public static (int Cols, int Rows) ComputeGridLayout(int itemCount, int availableRows, int windowWidth, int colWidth)
    {
        if (itemCount <= 0)
            return (1, 0);
        if (availableRows >= itemCount)
            return (1, itemCount);
        var safeAvail = Math.Max(1, availableRows);
        var neededCols = (int)Math.Ceiling((double)itemCount / safeAvail);
        var maxCols = Math.Max(1, windowWidth / Math.Max(1, colWidth));
        var cols = Math.Clamp(neededCols, 1, maxCols);
        var rows = (int)Math.Ceiling((double)itemCount / cols);
        return (cols, rows);
    }

    public static void ClearFrom(int top)
    {
        if (!Console.IsInputRedirected)
        {
            Console.SetCursorPosition(0, top);
            Console.Write(Ansi.ClearToEnd);
        }
    }

    public static int RenderMenu(
        IReadOnlyList<string> breadcrumbs,
        IReadOnlyList<string> options,
        string? headerSuffix = null,
        string? subtitle = null)
    {
        var top = Console.IsInputRedirected ? 0 : Console.CursorTop;
        Console.WriteLine($"\n{FormatBreadcrumbs(breadcrumbs)}{(headerSuffix is not null ? $"  {headerSuffix}" : "")}");
        if (subtitle is not null)
            Console.WriteLine($"  {subtitle}");
        Console.WriteLine();
        var split = options.Select(o =>
        {
            var idx = o.IndexOf(" (", StringComparison.Ordinal);
            return idx >= 0 ? (Label: o[..idx], Note: o[(idx + 1)..]) : (Label: o, Note: (string?)null);
        }).ToList();
        var hasNotes = split.Any(x => x.Note is not null);
        var labelWidth = hasNotes ? split.Max(x => x.Label.Length) : 0;

        foreach (var (label, note) in split)
        {
            Console.WriteLine(note is not null
                ? $"  {label.PadRight(labelWidth)}  {note}"
                : $"  {label}");
        }
        return top;
    }

    public void AddStep(string name, Func<(StepOutcome Outcome, int LinesRendered)> step, Action<int>? clear = null)
    {
        _steps.AddLast(new WorkflowNode(
            name,
            () =>
            {
                var (outcome, lines) = step();
                _pendingOutcome = outcome;
                return lines;
            },
            clear));
    }

    private StepOutcome _pendingOutcome = StepOutcome.Next;

    public int? StartTopOf(string stepName)
    {
        for (var node = _steps.First; node is not null; node = node.Next)
        {
            if (node.Value.Name == stepName)
                return node.Value.StartTop;
        }
        return null;
    }

    public bool Run()
    {
        var current = _steps.First;
        while (current is not null)
        {
            if (!Console.IsInputRedirected)
                current.Value.StartTop = Console.CursorTop;
            current.Value.LinesRendered = current.Value.Run();
            switch (_pendingOutcome)
            {
                case StepOutcome.Complete:
                    return true;
                case StepOutcome.Cancel:
                    return false;
                case StepOutcome.Back:
                    current.Value.Clear(current.Value.StartTop);
                    current = current.Previous;
                    if (current is null)
                        return false;
                    current.Value.Clear(current.Value.StartTop);
                    break;
                default:
                    current = current.Next;
                    break;
            }
        }
        return true;
    }
}
