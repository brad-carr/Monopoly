using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{
    public static Dialog CreateOfflineGameDialog(
        GameSettings initial,
        Action<GameSettings> onStart,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        var bots = Math.Clamp(initial.BotPlayers, 1, 4);
        var personaRoster = BotPersonaRoster;
        var selected = new[] { 0, 1, 2, 3 };
        if (initial.BotPersonas is { Length: > 0 } savedPersonas)
        {
            for (var i = 0; i < Math.Min(savedPersonas.Length, selected.Length); i++)
            {
                var found = Array.FindIndex(personaRoster, p => string.Equals(p.Name, savedPersonas[i], StringComparison.OrdinalIgnoreCase));
                if (found >= 0) selected[i] = found;
            }
        }

        var dialog = new Dialog
        {
            Title = " New Offline Game ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 54,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 10),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var botsLbl = new Label { X = 1, Y = 1, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var botRows = new View { X = 1, Y = 3, Width = Dim.Fill(1), Height = Dim.Auto(DimAutoStyle.Content), CanFocus = true };
        var hintContainer = new View
        {
            X = 1,
            Y = 3 + bots + 1,
            Width = Dim.Fill(1),
            Height = 1,
        };
        var hintBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
        void AddHintPart(int x, string text, Terminal.Gui.Drawing.Color fg)
        {
            var l = new Label { X = x, Y = 0, Width = text.Length, Height = 1, Text = text };
            l.SetScheme(new Terminal.Gui.Drawing.Scheme(new Terminal.Gui.Drawing.Attribute(fg, hintBg)));
            hintContainer.Add(l);
        }
        var hx = 0;
        foreach (var (text, fg) in new[]
        {
            ("←/→", MonopolyTheme.Gold),
            (" adjust bots/personas   ", Terminal.Gui.Drawing.Color.Gray),
            ("Enter", MonopolyTheme.Gold),
            (" start", Terminal.Gui.Drawing.Color.Gray),
        })
        {
            AddHintPart(hx, text, fg);
            hx += text.Length;
        }

        void RebuildBotRows()
        {
            botRows.RemoveAll();
            for (var i = 0; i < bots; i++)
            {
                var idx = i;
                var rowLbl = new Label { X = 1, Y = i, Width = 26, Height = 1, CanFocus = true };
                var styleLbl = new Label { X = 27, Y = i, Width = Dim.Fill(1), Height = 1 };
                var styleBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
                styleLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Muted, styleBg, Terminal.Gui.Drawing.TextStyle.Italic)));
                void UpdateRow()
                {
                    var p = personaRoster[selected[idx]];
                    rowLbl.Text = $"Bot {idx + 1}: [{p.Name,-16}]";
                    styleLbl.Text = $"- {p.Style}";
                    rowLbl.SetNeedsDraw();
                    styleLbl.SetNeedsDraw();
                }
                UpdateRow();
                rowLbl.KeyDown += (_, e) =>
                {
                    if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
                    {
                        selected[idx] = (selected[idx] - 1 + personaRoster.Length) % personaRoster.Length;
                        UpdateRow();
                        e.Handled = true;
                    }
                    else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight || e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                    {
                        selected[idx] = (selected[idx] + 1) % personaRoster.Length;
                        UpdateRow();
                        e.Handled = true;
                    }
                };
                rowLbl.MouseEvent += (_, e) =>
                {
                    if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                    {
                        selected[idx] = (selected[idx] + 1) % personaRoster.Length;
                        UpdateRow();
                        e.Handled = true;
                    }
                };
                botRows.Add(rowLbl, styleLbl);
            }
            hintContainer.Y = 3 + bots + 1;
            botRows.SetNeedsLayout();
            dialog.SetNeedsLayout();
        }

        void Refresh()
        {
            botsLbl.Text = $" Bot opponents:        [{bots}]";
            botsLbl.SetNeedsDraw();
            RebuildBotRows();
        }
        Refresh();

        botsLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft && bots > 1)
            {
                bots--;
                Refresh();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight && bots < 4)
            {
                bots++;
                Refresh();
                e.Handled = true;
            }
        };

        dialog.Add(botsLbl, botRows, hintContainer);

        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(cancelBtn);

        var startBtn = new Button { Text = "Start", IsDefault = true };
        startBtn.Accepting += (_, e) =>
        {
            var chosen = Enumerable.Range(0, bots).Select(i => personaRoster[selected[i]].Name).ToArray();
            onStart(initial with { HumanPlayers = 1, BotPlayers = bots, BotPersonas = chosen });
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(startBtn);

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                dialog.RequestStop();
                e.Handled = true;
            }
        };

        botsLbl.SetFocus();
        return dialog;
    }

}
