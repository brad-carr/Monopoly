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
        => string.Join(" > ", trail.Select((label, i) => i < trail.Count - 1 ? $"[{label}]" : label));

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
