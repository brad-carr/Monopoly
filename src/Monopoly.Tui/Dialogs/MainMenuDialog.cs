using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    public static Dialog CreateMainMenuDialog(
        bool isOnlineConnected,
        Action<MainMenuChoice> onChoice,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action? onSettings = null,
        Action? onLobby = null) =>
        CreateMainMenuDialog(isOnlineConnected, onChoice, out _, scheme, minTop, onSettings, onLobby);

    public static Dialog CreateMainMenuDialog(
        bool isOnlineConnected,
        Action<MainMenuChoice> onChoice,
        out Action<bool> setOnlineStatus,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action? onSettings = null,
        Action? onLobby = null)
    {
        var dialog = new Dialog
        {
            Title = " Monopoly (UK Edition) ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 46,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 9),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var lobbyBtn = new Button
        {
            X = Pos.Center(),
            Y = 1,
            Width = 24,
            Text = "1. Enter Lobby",
            Enabled = isOnlineConnected,
        };
        lobbyBtn.Accepting += (_, e) =>
        {
            if (onLobby is not null)
            {
                onLobby();
            }
            else
            {
                onChoice(MainMenuChoice.EnterLobby);
                dialog.RequestStop();
            }
            e.Handled = true;
        };

        var offlineBtn = new Button
        {
            X = Pos.Center(),
            Y = 3,
            Width = 24,
            IsDefault = true,
            Text = "2. Offline Game",
        };
        offlineBtn.Accepting += (_, e) =>
        {
            onChoice(MainMenuChoice.OfflineGame);
            dialog.RequestStop();
            e.Handled = true;
        };

        var settingsBtn = new Button
        {
            X = Pos.Center(),
            Y = 5,
            Width = 24,
            Text = "3. Settings",
        };
        settingsBtn.Accepting += (_, e) =>
        {
            if (onSettings is not null)
            {
                onSettings();
            }
            else
            {
                onChoice(MainMenuChoice.Settings);
                dialog.RequestStop();
            }
            e.Handled = true;
        };

        const string ServerOnlineText = "Server status: 🔌 Online";
        const string ServerUnavailableTextA = "Server status: ⏳ Unavailable";
        const string ServerUnavailableTextB = "Server status: ⌛ Unavailable";
        var statusLbl = new Label
        {
            X = 2,
            Y = 8,
            Width = Dim.Fill(2),
            Height = 1,
            Text = isOnlineConnected ? ServerOnlineText : ServerUnavailableTextA,
        };
        if (!isOnlineConnected)
        {
            var flip = false;
            var disposed = false;
            var timer = new Timer(_ =>
            {
                if (disposed) return;
                flip = !flip;
                try
                {
                    dialog.App?.Invoke(() =>
                    {
                        if (!disposed && !isOnlineConnected)
                        {
                            statusLbl.Text = flip ? ServerUnavailableTextB : ServerUnavailableTextA;
                            statusLbl.SetNeedsDraw();
                        }
                    });
                }
                catch (Terminal.Gui.App.NotInitializedException)
                {
                    // Dialog torn down before timer tick completed.
                }
            }, null, 600, 600);
            dialog.Disposing += (_, _) => { disposed = true; timer.Dispose(); };
        }
        setOnlineStatus = online =>
        {
            isOnlineConnected = online;
            lobbyBtn.Enabled = online;
            statusLbl.Text = online ? ServerOnlineText : ServerUnavailableTextA;
            lobbyBtn.SetNeedsDraw();
            statusLbl.SetNeedsDraw();
        };
        dialog.Add(lobbyBtn, offlineBtn, settingsBtn, statusLbl);

        var quitBtn = new Button { Text = "Quit" };
        quitBtn.Accepting += (_, e) =>
        {
            onChoice(MainMenuChoice.Quit);
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(quitBtn);

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc || e.KeyCode == Terminal.Gui.Drivers.KeyCode.Q)
            {
                onChoice(MainMenuChoice.Quit);
                dialog.RequestStop();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.D1 && isOnlineConnected)
            {
                if (onLobby is not null)
                {
                    onLobby();
                }
                else
                {
                    onChoice(MainMenuChoice.EnterLobby);
                    dialog.RequestStop();
                }
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.D2)
            {
                onChoice(MainMenuChoice.OfflineGame);
                dialog.RequestStop();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.D3)
            {
                if (onSettings is not null)
                {
                    onSettings();
                }
                else
                {
                    onChoice(MainMenuChoice.Settings);
                    dialog.RequestStop();
                }
                e.Handled = true;
            }
        };

        offlineBtn.SetFocus();
        return dialog;
    }

    private static void SetColoredHint(View container, Terminal.Gui.Drawing.Color bg, params (string Text, Terminal.Gui.Drawing.Color Color)[] parts)
    {
        container.RemoveAll();
        var hx = 0;
        foreach (var (text, col) in parts)
        {
            var l = new Label
            {
                X = hx,
                Y = 0,
                Width = text.Length,
                Height = 1,
                Text = text,
            };
            l.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(col, bg)));
            container.Add(l);
            hx += text.Length;
        }
        container.SetNeedsDraw();
    }

    private static Label CreateBotPersonaStyleLabel(int x, int y, Terminal.Gui.Drawing.Color bg)
    {
        var styleLbl = new Label { X = x, Y = y, Width = Dim.Fill(), Height = 1 };
        styleLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Muted, bg, Terminal.Gui.Drawing.TextStyle.Italic)));
        return styleLbl;
    }

    private static string FormatRuleToggle(bool enabled, string label) =>
        $"{(enabled ? "[x]" : "[ ]")} {label}";

    private static void WireRuleToggle(Label lbl, Action toggle)
    {
        lbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode is Terminal.Gui.Drivers.KeyCode.Space or Terminal.Gui.Drivers.KeyCode.Enter)
            {
                toggle();
                e.Handled = true;
            }
        };
        lbl.MouseEvent += (_, e) =>
        {
            if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
            {
                toggle();
                e.Handled = true;
            }
        };
    }

    public static IReadOnlyList<string> FormatOnlineUsers(
        IEnumerable<(string? Id, string Name)> users,
        string? myUserId)
    {
        var list = users.ToList();
        var dupNames = list
            .GroupBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return list
            .Select(u => myUserId is not null && u.Id == myUserId && dupNames.Contains(u.Name)
                ? $"{u.Name} (me)"
                : u.Name)
            .ToList();
    }

    public static readonly (string Name, string Style)[] BotPersonaRoster =
    [
        ("Del-boy", "The Broker"),
        ("Ebenezer Scrooge", "The Shark"),
        ("Fantastic Mr Fox", "The Dealmaker"),
        ("Suggs", "The Builder"),
        ("Wallace", "The Wildcard"),
        ("Sméagol", "The Hoarder"),
    ];

}
