using Terminal.Gui.Drivers;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

/// <summary>
/// Composable bot count and per-bot persona selector reusable across Offline Game and Create Room flows.
/// </summary>
public sealed class BotPersonaPickerView : View
{
    private readonly IReadOnlyList<(string Name, string Style)> _roster;
    private readonly int[] _selected;
    private readonly int _minBots;
    private int _maxBots;
    private readonly Label _countLbl;
    private readonly View _rows;
    private readonly Action<int, IReadOnlyList<string>>? _onChanged;

    public int BotCount { get; private set; }

    public IReadOnlyList<string> SelectedPersonas =>
        Enumerable.Range(0, BotCount).Select(i => _roster[_selected[i]].Name).ToArray();

    public BotPersonaPickerView(
        IReadOnlyList<(string Name, string Style)> roster,
        int initialBotCount = 1,
        int minBots = 0,
        int maxBots = 4,
        IReadOnlyList<string>? initialPersonas = null,
        Action<int, IReadOnlyList<string>>? onChanged = null)
    {
        _roster = roster;
        _minBots = minBots;
        _maxBots = maxBots;
        _onChanged = onChanged;
        BotCount = Math.Clamp(initialBotCount, minBots, maxBots);
        _selected = Enumerable.Range(0, Math.Max(4, maxBots)).Select(i => i % roster.Count).ToArray();

        if (initialPersonas is { Count: > 0 })
        {
            for (var i = 0; i < Math.Min(initialPersonas.Count, _selected.Length); i++)
            {
                var found = -1;
                for (var r = 0; r < roster.Count; r++)
                {
                    if (string.Equals(roster[r].Name, initialPersonas[i], StringComparison.OrdinalIgnoreCase))
                    {
                        found = r;
                        break;
                    }
                }
                if (found >= 0) _selected[i] = found;
            }
        }

        Width = Dim.Fill(1);
        Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 2);
        CanFocus = true;

        _countLbl = new Label { X = 0, Y = 0, Width = Dim.Fill(), Height = 1, CanFocus = true };
        _rows = new View { X = 0, Y = 1, Width = Dim.Fill(), Height = Dim.Auto(DimAutoStyle.Content), CanFocus = true };

        _countLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == KeyCode.CursorLeft && BotCount > _minBots)
            {
                BotCount--;
                Changed();
                e.Handled = true;
            }
            else if (e.KeyCode == KeyCode.CursorRight && BotCount < _maxBots)
            {
                BotCount++;
                Changed();
                e.Handled = true;
            }
        };

        Add(_countLbl, _rows);
        Refresh();
    }

    public void SetMaxBots(int maxBots)
    {
        _maxBots = Math.Max(_minBots, maxBots);
        if (BotCount > _maxBots)
            BotCount = _maxBots;
        Refresh();
    }

    private void Changed()
    {
        Refresh();
        _onChanged?.Invoke(BotCount, SelectedPersonas);
    }

    private void Refresh()
    {
        _countLbl.Text = $"Bot opponents:  [{BotCount}]  (←/→)";
        _countLbl.SetNeedsDraw();
        _rows.RemoveAll();
        for (var i = 0; i < BotCount; i++)
        {
            var idx = i;
            var row = new Label { X = 1, Y = i, Width = Dim.Fill(), Height = 1, CanFocus = true };
            void UpdateRow()
            {
                var p = _roster[_selected[idx]];
                row.Text = $"Bot {idx + 1}: [{p.Name,-16}] - {p.Style}";
                row.SetNeedsDraw();
            }
            UpdateRow();
            row.KeyDown += (_, e) =>
            {
                if (e.KeyCode == KeyCode.CursorLeft)
                {
                    _selected[idx] = (_selected[idx] - 1 + _roster.Count) % _roster.Count;
                    UpdateRow();
                    _onChanged?.Invoke(BotCount, SelectedPersonas);
                    e.Handled = true;
                }
                else if (e.KeyCode is KeyCode.CursorRight or KeyCode.Space)
                {
                    _selected[idx] = (_selected[idx] + 1) % _roster.Count;
                    UpdateRow();
                    _onChanged?.Invoke(BotCount, SelectedPersonas);
                    e.Handled = true;
                }
            };
            _rows.Add(row);
        }
        _rows.SetNeedsLayout();
        SetNeedsLayout();
    }
}
