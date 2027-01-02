using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    public static Dialog CreateNewGameDialog(
        GameSettings initial,
        Action<GameSettings> onStart,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<GameSettings>? onSave = null,
        Action<string>? onThemeChanged = null,
        Action<string>? onAlignmentChanged = null,
        Action<string>? onEditionChanged = null,
        bool isSettingsOnly = false)
    {
        var humans = Math.Clamp(initial.HumanPlayers, 0, 1);
        var bots = Math.Clamp(initial.BotPlayers, Math.Max(0, 2 - humans), 5 - humans);
        var auction = initial.AuctionOnDecline;
        var doubleGo = initial.DoubleGoOnLanding;
        var freeParking = initial.FreeParkingPot;

        var dialog = new Dialog
        {
            Title = " New Game ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 54,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 8),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var normalAttr = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal);
        var bg = normalAttr.Background;

        var humanNames = new string[5];
        for (var i = 0; i < 5; i++)
            humanNames[i] = initial.HumanNames is not null && i < initial.HumanNames.Length && !string.IsNullOrWhiteSpace(initial.HumanNames[i])
                ? initial.HumanNames[i]
                : i == 0 && (initial.HumanNames is null || initial.HumanNames.Length == 0) ? Environment.UserName : "";

        var rowY = 1;
        var humansLbl = new Label { X = 1, Y = rowY++, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var nameContainer = new View { X = 1, Y = rowY, Width = Dim.Fill(1), Height = Dim.Auto(DimAutoStyle.Content), CanFocus = true };
        var botsLbl = new Label { X = 1, Y = rowY + humans, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        rowY = rowY + humans + 2;
        var auctionLbl = new Label { X = 1, Y = rowY++, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var doubleGoLbl = new Label { X = 1, Y = rowY++, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var freeParkingLbl = new Label { X = 1, Y = rowY++, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        rowY++;
        var hintContainer = new View
        {
            X = 1,
            Y = rowY++,
            Width = Dim.Fill(1),
            Height = 1,
        };

        void SetHint(params (string Text, Terminal.Gui.Drawing.Color Color)[] parts) =>
            SetColoredHint(
                hintContainer,
                dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background,
                parts);

        void ShowPlayerHint() => SetHint(
            isSettingsOnly
                ? [("←/→", MonopolyTheme.Gold), (" adjust players", Terminal.Gui.Drawing.Color.Gray)]
                : [("←/→", MonopolyTheme.Gold), (" adjust players   ", Terminal.Gui.Drawing.Color.Gray), ("Enter", MonopolyTheme.Gold), (" start", Terminal.Gui.Drawing.Color.Gray)]);

        void ShowToggleHint() => SetHint(
            isSettingsOnly
                ? [("Space", MonopolyTheme.Gold), (" toggle", Terminal.Gui.Drawing.Color.Gray)]
                : [("Space", MonopolyTheme.Gold), (" toggle   ", Terminal.Gui.Drawing.Color.Gray), ("Enter", MonopolyTheme.Gold), (" start", Terminal.Gui.Drawing.Color.Gray)]);

        void ShowNameHint() => SetHint(
            isSettingsOnly
                ? [("Type", MonopolyTheme.Gold), (" player name", Terminal.Gui.Drawing.Color.Gray)]
                : [("Type", MonopolyTheme.Gold), (" player name   ", Terminal.Gui.Drawing.Color.Gray), ("Enter", MonopolyTheme.Gold), (" start", Terminal.Gui.Drawing.Color.Gray)]);

        var startBtn = new Button { Text = "Start Game", IsDefault = true };

        bool NamesValid()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < humans; i++)
            {
                var trimmed = humanNames[i].Trim();
                if (trimmed.Length == 0 || !seen.Add(trimmed))
                    return false;
            }
            return true;
        }

        void UpdateStartEnabled()
        {
            var valid = NamesValid();
            startBtn.Enabled = valid;
            if (!valid)
                SetHint(("⚠ Player names must be non-empty and unique.", Terminal.Gui.Drawing.Color.BrightRed));
        }

        void RebuildNameFields()
        {
            nameContainer.RemoveAll();
            var lbl = new Label { X = 1, Y = 0, Width = 13, Height = 1, Text = "Player name:" };
            var tf = new TextField { X = 23, Y = 0, Width = 20, Text = humanNames[0] };
            tf.TextChanged += (_, _) =>
            {
                humanNames[0] = tf.Text;
                UpdateStartEnabled();
            };
            tf.HasFocusChanged += (_, e) => { if (e.NewValue && NamesValid()) ShowNameHint(); };
            nameContainer.Add(lbl, tf);
            nameContainer.Y = 1;
            var offset = 3;
            botsLbl.Visible = !isSettingsOnly;
            botsLbl.Y = offset;
            var rulesY = isSettingsOnly ? offset : offset + 2;
            auctionLbl.Y = rulesY;
            doubleGoLbl.Y = rulesY + 1;
            freeParkingLbl.Y = rulesY + 2;
            hintContainer.Y = rulesY + 8;
            nameContainer.SetNeedsLayout();
            dialog.SetNeedsLayout();
            UpdateStartEnabled();
        }

        ShowPlayerHint();
        humansLbl.HasFocusChanged += (_, e) => { if (e.NewValue) ShowPlayerHint(); };
        botsLbl.HasFocusChanged += (_, e) => { if (e.NewValue) ShowPlayerHint(); };
        auctionLbl.HasFocusChanged += (_, e) => { if (e.NewValue) ShowToggleHint(); };
        doubleGoLbl.HasFocusChanged += (_, e) => { if (e.NewValue) ShowToggleHint(); };
        freeParkingLbl.HasFocusChanged += (_, e) => { if (e.NewValue) ShowToggleHint(); };

        void Refresh()
        {
            humansLbl.Visible = false;
            botsLbl.Text = $" Bot players:          [{bots}]";
            auctionLbl.Text = $" {(auction ? "[x]" : "[ ]")} Auction on decline";
            doubleGoLbl.Text = $" {(doubleGo ? "[x]" : "[ ]$")} Double GO on landing ({BoardView.ActiveCurrencySymbol}400)";
            freeParkingLbl.Text = $" {(freeParking ? "[x]" : "[ ]")} Free Parking pot";
            humansLbl.SetNeedsDraw();
            botsLbl.SetNeedsDraw();
            auctionLbl.SetNeedsDraw();
            doubleGoLbl.SetNeedsDraw();
            freeParkingLbl.SetNeedsDraw();
        }

        RebuildNameFields();

        humansLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight && humans < 5)
            {
                humans++;
                if (humans + bots > 5) bots = 5 - humans;
                RebuildNameFields();
                Refresh();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft && humans > 0)
            {
                humans--;
                if (humans + bots < 2) bots = 2 - humans;
                RebuildNameFields();
                Refresh();
                e.Handled = true;
            }
        };

        botsLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight && bots < 5)
            {
                bots++;
                if (humans + bots > 5)
                {
                    humans = 5 - bots;
                    RebuildNameFields();
                }
                Refresh();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft && humans + bots > 2 && bots > 0)
            {
                bots--;
                Refresh();
                e.Handled = true;
            }
        };

        void WireToggle(Label lbl, Action toggle)
        {
            lbl.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                {
                    toggle();
                    Refresh();
                    e.Handled = true;
                }
            };
        }

        WireToggle(auctionLbl, () => auction = !auction);
        WireToggle(doubleGoLbl, () => doubleGo = !doubleGo);
        WireToggle(freeParkingLbl, () => freeParking = !freeParking);

        dialog.Add(humansLbl, nameContainer, botsLbl, auctionLbl, doubleGoLbl, freeParkingLbl, hintContainer);
        Refresh();

        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(cancelBtn);


        var themeNames = MonopolyTheme.All.Select(t => t.Name).ToList();
        var themeIdx = Math.Max(0, themeNames.FindIndex(n => string.Equals(n, initial.Theme ?? MonopolyTheme.Current.Name, StringComparison.OrdinalIgnoreCase)));
        var themeLbl = new Label
        {
            X = 2,
            Y = Pos.Bottom(freeParkingLbl) + 1,
            Width = Dim.Fill(2),
            Height = 1,
            CanFocus = true,
            Text = $"Theme:                [{themeNames[themeIdx]}]",
        };
        void RotateTheme(int delta)
        {
            themeIdx = (themeIdx + delta + themeNames.Count) % themeNames.Count;
            var name = themeNames[themeIdx];
            themeLbl.Text = $"Theme:                [{name}]";
            themeLbl.SetNeedsDraw();
            MonopolyTheme.SetCurrent(name);
            var nextScheme = MonopolyTheme.CreateDialogScheme();
            if (nextScheme is not null)
                dialog.SetScheme(nextScheme);
            SetHint(("←/→", MonopolyTheme.Gold), (" rotate theme", MonopolyTheme.Muted));
            onThemeChanged?.Invoke(name);
            dialog.SetNeedsDraw();
        }
        themeLbl.HasFocusChanged += (_, e) =>
        {
            if (e.NewValue)
                SetHint(("←/→", MonopolyTheme.Gold), (" rotate theme", MonopolyTheme.Muted));
        };
        themeLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight)
            {
                RotateTheme(+1);
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
            {
                RotateTheme(-1);
                e.Handled = true;
            }
        };
        dialog.Add(themeLbl);

        string[] alignNames = ["Top Left", "Centre"];
        var alignIdx = string.Equals(initial.Alignment, "Centre", StringComparison.OrdinalIgnoreCase)
            || string.Equals(initial.Alignment, "Center", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        var alignLbl = new Label
        {
            X = 2,
            Y = Pos.Bottom(themeLbl),
            Width = Dim.Fill(2),
            Height = 1,
            CanFocus = true,
            Text = $"Alignment:            [{alignNames[alignIdx]}]",
        };
        void RotateAlignment(int delta)
        {
            alignIdx = (alignIdx + delta + alignNames.Length) % alignNames.Length;
            var name = alignNames[alignIdx];
            alignLbl.Text = $"Alignment:            [{name}]";
            alignLbl.SetNeedsDraw();
            onAlignmentChanged?.Invoke(name);
        }
        alignLbl.HasFocusChanged += (_, e) =>
        {
            if (e.NewValue)
                SetHint(("←/→", MonopolyTheme.Gold), (" rotate alignment", MonopolyTheme.Muted));
        };
        alignLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight)
            {
                RotateAlignment(+1);
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
            {
                RotateAlignment(-1);
                e.Handled = true;
            }
        };
        dialog.Add(alignLbl);

        var editions = Monopoly.Core.Data.EditionLoader.ListAvailableEditions().ToList();
        if (editions.Count == 0)
            editions.Add(new Monopoly.Core.Data.EditionSummary("uk", "UK Edition", $"{BoardView.ActiveCurrencySymbol}"));
        var initialEdition = string.IsNullOrWhiteSpace(initial.Edition)
            ? Monopoly.Core.Data.EditionLoader.DetectDefaultEdition()
            : initial.Edition;
        var editionIdx = Math.Max(0, editions.FindIndex(ed => string.Equals(ed.Code, initialEdition, StringComparison.OrdinalIgnoreCase)));
        var editionLbl = new Label
        {
            X = 2,
            Y = Pos.Bottom(alignLbl),
            Width = Dim.Fill(2),
            Height = 1,
            CanFocus = true,
            Text = $"Edition:              [{editions[editionIdx].Name} ({editions[editionIdx].CurrencySymbol})]",
        };
        void RotateEdition(int delta)
        {
            editionIdx = (editionIdx + delta + editions.Count) % editions.Count;
            var ed = editions[editionIdx];
            editionLbl.Text = $"Edition:              [{ed.Name} ({ed.CurrencySymbol})]";
            editionLbl.SetNeedsDraw();
            onEditionChanged?.Invoke(ed.Code);
        }
        editionLbl.HasFocusChanged += (_, e) =>
        {
            if (e.NewValue)
                SetHint(("←/→", MonopolyTheme.Gold), (" rotate edition", MonopolyTheme.Muted));
        };
        editionLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight)
            {
                RotateEdition(+1);
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
            {
                RotateEdition(-1);
                e.Handled = true;
            }
        };
        dialog.Add(editionLbl);

        if (onSave is not null)
        {
            var saveBtn = new Button { Text = "Save", IsDefault = isSettingsOnly };
            saveBtn.Accepting += (_, e) =>
            {
                onSave(initial with
                {
                    HumanPlayers = humans,
                    BotPlayers = bots,
                    AuctionOnDecline = auction,
                    DoubleGoOnLanding = doubleGo,
                    FreeParkingPot = freeParking,
                    HumanNames = humanNames.Where(n => !string.IsNullOrWhiteSpace(n)).ToArray(),
                    Theme = themeNames[themeIdx],
                    Alignment = alignNames[alignIdx],
                    Edition = editions[editionIdx].Code,
                });
                SetHint(("✓ Saved to config.toml", Terminal.Gui.Drawing.Color.BrightGreen));
                if (isSettingsOnly)
                    dialog.RequestStop();
                e.Handled = true;
            };
            dialog.AddButton(saveBtn);
        }

        if (!isSettingsOnly)
        {
            startBtn.Accepting += (_, e) =>
            {
                if (!NamesValid())
                {
                    e.Handled = true;
                    return;
                }
                var next = initial with
                {
                    HumanPlayers = humans,
                    BotPlayers = bots,
                    AuctionOnDecline = auction,
                    DoubleGoOnLanding = doubleGo,
                    FreeParkingPot = freeParking,
                    HumanNames = humanNames.Where(n => !string.IsNullOrWhiteSpace(n)).ToArray(),
                    Theme = themeNames[themeIdx],
                    Alignment = alignNames[alignIdx],
                    Edition = editions[editionIdx].Code,
                };
                dialog.RequestStop();
                onStart(next);
                e.Handled = true;
            };
            dialog.AddButton(startBtn);
        }

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                dialog.RequestStop();
                e.Handled = true;
            }
        };

        humansLbl.SetFocus();
        return dialog;
    }

    public enum MainMenuChoice { None, EnterLobby, OfflineGame, Settings, Quit }

}
