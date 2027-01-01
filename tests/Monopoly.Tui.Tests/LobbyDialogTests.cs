using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui.Tests;

public sealed class LobbyDialogTests
{
    private static Button FindBtn(Dialog dlg, string text) =>
        dlg.Buttons.FirstOrDefault(b => b.Text.Contains(text))
        ?? dlg.SubViews.OfType<View>()
            .SelectMany(v => v.SubViews.OfType<View>())
            .SelectMany(v => v.SubViews.OfType<Button>())
            .First(b => b.Text.Contains(text));

    [Fact]
    public void MainMenuDialog_DisablesLobbyWhenOffline_AndShowsStatus()
    {
        var offlineDlg = TuiDialogs.CreateMainMenuDialog(isOnlineConnected: false, _ => { });
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(offlineDlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var offlineScreen = app.Driver.ToString()!;
        Assert.Contains("Unavailable", offlineScreen);
        Assert.False(offlineDlg.SubViews.OfType<Button>().First(b => b.Text.Contains("Enter Lobby")).Enabled);

        var onlineDlg = TuiDialogs.CreateMainMenuDialog(isOnlineConnected: true, _ => { });
        app.Begin(onlineDlg);
        app.LayoutAndDraw(true);

        var onlineScreen = app.Driver.ToString()!;
        Assert.Contains("Online", onlineScreen);
        Assert.True(onlineDlg.SubViews.OfType<Button>().First(b => b.Text.Contains("Enter Lobby")).Enabled);
    }

    [Fact]
    public void MainMenuDialog_InvokesOnLobbyAndOnSettingsCallbacksWithoutClosing()
    {
        var lobbyCalls = 0;
        var settingsCalls = 0;
        var choiceCalls = 0;

        var dlg = TuiDialogs.CreateMainMenuDialog(
            isOnlineConnected: true,
            _ => choiceCalls++,
            onSettings: () => settingsCalls++,
            onLobby: () => lobbyCalls++);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        dlg.NewKeyDownEvent(new Key(KeyCode.D1));
        dlg.NewKeyDownEvent(new Key(KeyCode.D3));

        Assert.Equal(1, lobbyCalls);
        Assert.Equal(1, settingsCalls);
        Assert.Equal(0, choiceCalls);
    }

    [Fact]
    public void LobbyDialog_UpdatesUsersRoomsChatAndInvokesCallbacks()
    {
        var sentChats = new List<string>();
        var created = new List<(string Name, int Max, int Bots, int MinRank)>();
        var joined = new List<string>();

        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: msg => sentChats.Add(msg),
            onCreateRoom: (name, max, bots, minRank) => created.Add((name, max, bots, minRank)),
            onJoinRoom: rid => joined.Add(rid),
            out var updateLobby,
            out var appendChat);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        Assert.Contains("Online Lobby — Brad", app.Driver.ToString()!);

        updateLobby(["Brad", "Alice"], [("r1", "Friday (2/4)"), ("r2", "High (1/2)")]);
        appendChat("Alice: Hello!");
        app.LayoutAndDraw(true);

        var screen = app.Driver.ToString()!;
        Assert.Contains("Alice", screen);
        Assert.Contains("Friday (2/4)", screen);
        Assert.Contains("Alice: Hello!", screen);

        // Blank chat ignored
        var chatInput = dlg.SubViews.OfType<View>().SelectMany(v => v.SubViews.OfType<TextField>()).First();
        var sendBtn = dlg.SubViews.OfType<View>().SelectMany(v => v.SubViews.OfType<Button>()).First(b => b.Text.Contains("Send"));
        chatInput.Text = "   ";
        sendBtn.NewKeyDownEvent(Key.Enter);
        Assert.Empty(sentChats);

        // Valid chat trimmed and sent
        chatInput.Text = "  gg wp  ";
        sendBtn.NewKeyDownEvent(Key.Enter);
        Assert.Equal(["gg wp"], sentChats);
        Assert.Equal("", chatInput.Text);

        // Join Room uses selected room ID
        var roomsList = dlg.SubViews.OfType<View>().SelectMany(v => v.SubViews.OfType<ListView>()).ElementAt(1);
        roomsList.SelectedItem = 1;
        var joinBtn = FindBtn(dlg, "Join Room");
        joinBtn.NewKeyDownEvent(Key.Enter);
        Assert.Equal(["r2"], joined);

        // Chat caps at 50 entries
        for (var i = 0; i < 60; i++)
            appendChat($"msg-{i}");
        var chatList = dlg.SubViews.OfType<View>().SelectMany(v => v.SubViews.OfType<ListView>()).ElementAt(2);
        Assert.Equal(50, chatList.Source!.Count);

        // Inline Create Room step transitions breadcrumb and submits
        var createBtn = FindBtn(dlg, "Create Room");
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);
        Assert.Contains("Lobby  ▸  Create Room", app.Driver.ToString()!);
        Assert.Contains("Auction on decline", app.Driver.ToString()!);
        Assert.Contains("Double GO on landing", app.Driver.ToString()!);
        Assert.Contains("Free Parking pot", app.Driver.ToString()!);
        Assert.Contains("Bot 1:", app.Driver.ToString()!);

        // Submit Create transitions to Awaiting Players and fires callback
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);
        Assert.Single(created);
        Assert.Equal(("Brad's Room", 4, 1, 0), created[0]);
        Assert.Contains("Awaiting Players", app.Driver.ToString()!);
    }

    [Fact]
    public void FormatOnlineUsers_AppendsMeOnlyWhenDisplayNameDuplicated()
    {
        // Single Brad -> no suffix
        Assert.Equal(["Brad"], TuiDialogs.FormatOnlineUsers([("u1", "Brad")], "u1"));

        // Two Brads -> only my userId gets (me)
        Assert.Equal(
            ["Brad (me)", "Alice", "Brad"],
            TuiDialogs.FormatOnlineUsers([("u1", "Brad"), ("u2", "Alice"), ("u3", "Brad")], "u1"));

        // Case-insensitive duplicate detection
        Assert.Equal(
            ["brad (me)", "Brad"],
            TuiDialogs.FormatOnlineUsers([("u1", "brad"), ("u2", "Brad")], "u1"));

        // Unknown myUserId -> no suffix
        Assert.Equal(
            ["Brad", "Brad"],
            TuiDialogs.FormatOnlineUsers([("u1", "Brad"), ("u2", "Brad")], null));
    }

    [Fact]
    public void CreateRoom_TabAdvancesThroughAllWidgets()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var createBtn = FindBtn(dlg, "Create Room");
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);

        var createPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<TextField>().Any());
        var roomNameInput = createPanel.SubViews.OfType<TextField>().First();
        roomNameInput.SetFocus();
        app.LayoutAndDraw(true);

        var focusedLabels = new List<string>();
        var current = dlg.MostFocused;
        Assert.IsType<TextField>(current);
        focusedLabels.Add("TextField:" + current!.Text);

        for (var i = 0; i < 10; i++)
        {
            app.Keyboard.RaiseKeyDownEvent(Key.Tab);
            app.LayoutAndDraw(true);
            current = dlg.MostFocused;
            focusedLabels.Add(current is null ? "null" : $"{current.GetType().Name}:{current.Text}");
        }

        Assert.Contains(focusedLabels, s => s.StartsWith("Label:Max players"));
        Assert.Contains(focusedLabels, s => s.StartsWith("Label:Bot opponents"));
        Assert.Contains(focusedLabels, s => s.StartsWith("Label:Min rank"));
        Assert.Contains(focusedLabels, s => s.Contains("Auction on decline"));
        Assert.Contains(focusedLabels, s => s.Contains("Double GO on landing"));
        Assert.Contains(focusedLabels, s => s.Contains("Free Parking pot"));
        Assert.Contains(focusedLabels, s => s.Contains("Bot 1:"));
    }

    [Fact]
    public void CreateRoom_UsesInitialHouseRules()
    {
        var settings = new TuiDialogs.GameSettings(
            AuctionOnDecline: true,
            DoubleGoOnLanding: true,
            FreeParkingPot: false);

        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _,
            initialSettings: settings);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var createBtn = FindBtn(dlg, "Create Room");
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);

        var screen = app.Driver.ToString()!;
        Assert.Contains("[x] Auction on decline", screen);
        Assert.Contains("[x] Double GO on landing (£400)", screen);
        Assert.Contains("[ ] Free Parking pot", screen);
    }

    [Fact]
    public void SettingsDialog_ToggleHintSaysSaveNotStart()
    {
        var dlg = TuiDialogs.CreateNewGameDialog(
            new TuiDialogs.GameSettings(),
            _ => { },
            isSettingsOnly: true);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var auctionLbl = dlg.SubViews.OfType<Label>().First(l => l.Text.Contains("Auction on decline"));
        auctionLbl.SetFocus();
        app.LayoutAndDraw(true);

        var screen = app.Driver.ToString()!;
        Assert.DoesNotContain("Enter", screen);
        Assert.Contains("Space toggle", screen);
    }

    [Fact]
    public void CreateRoom_ShowsContextualHints()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var createBtn = FindBtn(dlg, "Create Room");
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);

        // Focus room name input
        var createPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<TextField>().Any());
        createPanel.SubViews.OfType<TextField>().First().SetFocus();
        app.LayoutAndDraw(true);
        Assert.Contains("Type room name", app.Driver.ToString()!);

        // Advance to Max players
        app.Keyboard.RaiseKeyDownEvent(Key.Tab);
        app.LayoutAndDraw(true);
        Assert.Contains("←/→ adjust", app.Driver.ToString()!);

        // Advance to Auction on decline (Max -> Bot -> Rank -> Auction)
        app.Keyboard.RaiseKeyDownEvent(Key.Tab);
        app.Keyboard.RaiseKeyDownEvent(Key.Tab);
        app.Keyboard.RaiseKeyDownEvent(Key.Tab);
        app.LayoutAndDraw(true);
        Assert.Contains("Space toggle", app.Driver.ToString()!);

        // Advance to Bot 1 (Auction -> DoubleGo -> FreeParking -> Bot 1)
        app.Keyboard.RaiseKeyDownEvent(Key.Tab);
        app.Keyboard.RaiseKeyDownEvent(Key.Tab);
        app.Keyboard.RaiseKeyDownEvent(Key.Tab);
        app.LayoutAndDraw(true);
        Assert.Contains("←/→ cycle bot", app.Driver.ToString()!);
    }

    [Fact]
    public void CreateRoom_BotRowNotDoubleIndented_AndBlankLineBeforeHint()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var createBtn = FindBtn(dlg, "Create Room");
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);

        var createPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<TextField>().Any());
        var botRows = createPanel.SubViews.OfType<View>().First(v => v.SubViews.OfType<Label>().Any(l => l.Text.Contains("Bot 1:")));
        var botRow = botRows.SubViews.OfType<Label>().First(l => l.Text.Contains("Bot 1:"));

        // Bot row must align at X = 0 inside botRows (which is already at X = 1)
        Assert.Equal(0, botRow.Frame.X);

        // Style label must be italic
        var styleLbl = botRows.SubViews.OfType<Label>().First(l => l.Text.Contains("The Broker"));
        Assert.True(styleLbl.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Style.HasFlag(Terminal.Gui.Drawing.TextStyle.Italic));

        // Blank line between last bot row (botCount = 1 => Y = 11) and hint line (Y = 13)
        var hintContainer = createPanel.SubViews.OfType<View>().First(v => v.SubViews.OfType<Label>().Any(l => l.Text == "Type"));
        Assert.Equal(botRows.Frame.Y + 1 + 1, hintContainer.Frame.Y);
    }

    [Fact]
    public void LobbyDialog_HidesBreadcrumbOnLobby_AndStylesSectionHeaders()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Breadcrumb hidden on Lobby step
        var breadcrumb = dlg.SubViews.OfType<Label>().First(l => l.Text == "Lobby");
        Assert.False(breadcrumb.Visible);

        // Section headers bold
        var lobbyPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<ListView>().Any());
        foreach (var headerText in new[] { "Online players:", "Rooms:", "Lobby chat:" })
        {
            var lbl = lobbyPanel.SubViews.OfType<Label>().First(l => l.Text == headerText);
            Assert.True(lbl.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Style.HasFlag(Terminal.Gui.Drawing.TextStyle.Bold));
        }

        // Entering Create Room shows breadcrumb
        var createBtn = FindBtn(dlg, "Create Room");
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);
        Assert.True(breadcrumb.Visible);
        Assert.Contains("Lobby  ▸  Create Room", breadcrumb.Text);
    }

    [Fact]
    public void LobbyDialog_PositionsLobbyChatTwoRowsBelowOnlinePlayers()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out var updateLobby,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var lobbyPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<ListView>().Any());
        var chatLbl = lobbyPanel.SubViews.OfType<Label>().First(l => l.Text == "Lobby chat:");

        // 1 online player -> actionRow at Y=4, chatLbl at Y=6
        updateLobby(["Brad"], []);
        app.LayoutAndDraw(true);
        Assert.Equal(6, chatLbl.Frame.Y);

        // 3 online players -> actionRow at Y=6, chatLbl at Y=8
        updateLobby(["Brad", "Alice", "Bob"], []);
        app.LayoutAndDraw(true);
        Assert.Equal(8, chatLbl.Frame.Y);

        // chatInput and sendBtn sit right below chatList (not floating at Y=17)
        var chatInput = lobbyPanel.SubViews.OfType<TextField>().First();
        var sendBtn = lobbyPanel.SubViews.OfType<Button>().First(b => b.Text.Contains("Send"));
        Assert.Equal(chatInput.Frame.Y, sendBtn.Frame.Y);
        Assert.Equal(17, chatInput.Frame.Y);
    }

    [Fact]
    public void LobbyDialog_FocusesCreateRoomByDefault()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var focused = dlg.MostFocused;
        Assert.IsType<Button>(focused);
        Assert.Contains("Create Room", focused!.Text);
    }

    [Fact]
    public void CreateRoom_TransitionsToAwaitingPlayersStep()
    {
        var created = new List<(string Name, int Max, int Bots, int MinRank)>();
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (name, max, bots, minRank) => created.Add((name, max, bots, minRank)),
            onJoinRoom: _ => { },
            out _,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var createBtn = FindBtn(dlg, "Create Room");
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);

        // Submit Create -> transitions to Awaiting Players
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);

        var screen = app.Driver.ToString()!;
        Assert.Single(created);
        Assert.Contains("Lobby  ▸  Create Room  ▸  Awaiting Players", screen);
        Assert.Contains("Awaiting players", screen);
    }

    [Fact]
    public void LobbyDialog_DoubleClickRoomJoinsRoom()
    {
        var joined = new List<string>();
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: rid => joined.Add(rid),
            out var updateLobby,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        updateLobby(["Brad"], [("r1", "Friday (2/4)"), ("r2", "High (1/2)")]);
        app.LayoutAndDraw(true);

        var lobbyPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<ListView>().Any());
        var roomsList = lobbyPanel.SubViews.OfType<ListView>().ElementAt(1);
        roomsList.SelectedItem = 1;
        roomsList.NewKeyDownEvent(Key.Enter);
        Assert.Equal(["r2"], joined);
    }

    [Fact]
    public void CreateRoom_AwaitingPlayers_ShowsHouseRulesBotNamesAndAvailableSlots()
    {
        var settings = new TuiDialogs.GameSettings(
            AuctionOnDecline: true,
            DoubleGoOnLanding: false,
            FreeParkingPot: true);

        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _,
            initialSettings: settings);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var createBtn = FindBtn(dlg, "Create Room");
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);

        // Submit Create (default: maxPlayers=4, botCount=1)
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);

        var screen = app.Driver.ToString()!;
        Assert.Contains("Auction on decline", screen);
        Assert.Contains("Free Parking pot", screen);
        Assert.Contains("Brad", screen);
        Assert.Contains("Del-boy", screen);
        Assert.DoesNotContain("The Broker", screen);
        Assert.Contains("Available", screen);
    }

    [Fact]
    public void LobbyDialog_RoomUpdatedTransitionsToAwaitingPlayers_AndShowsCountdownOrAbort()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Alice",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _,
            out var showRoom);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Room full -> countdown active
        showRoom("Brad's Room", 3, [("Brad", true), ("Del-boy", true), ("Alice", true)], DateTimeOffset.UtcNow.AddSeconds(5));
        app.LayoutAndDraw(true);
        var fullScreen = app.Driver.ToString()!;
        Assert.Contains("Awaiting Players", fullScreen);
        Assert.Contains("Brad", fullScreen);
        Assert.Contains("Alice", fullScreen);
        Assert.Contains("Starting in", fullScreen);

        // Player leaves -> countdown aborted
        showRoom("Brad's Room", 3, [("Brad", true), ("Del-boy", true)], null);
        app.LayoutAndDraw(true);
        var abortedScreen = app.Driver.ToString()!;
        Assert.Contains("Available", abortedScreen);
        Assert.DoesNotContain("Starting in", abortedScreen);
    }

    [Fact]
    public void CreateRoom_FocusesCreateButtonByDefault()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var createBtn = FindBtn(dlg, "Create Room");
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);

        Assert.True(createBtn.IsDefault);
        Assert.Same(createBtn, dlg.MostFocused);
    }

    [Fact]
    public void LobbyDialog_JoinRoomDisabledWhenNoRoomSelected()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out var updateLobby,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var joinBtn = FindBtn(dlg, "Join Room");
        Assert.False(joinBtn.Enabled);

        updateLobby(["Brad"], [("r1", "Friday (2/4)")]);
        app.LayoutAndDraw(true);
        var lobbyPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<ListView>().Any());
        var roomsList = lobbyPanel.SubViews.OfType<ListView>().ElementAt(1);
        roomsList.SelectedItem = 0;
        app.LayoutAndDraw(true);
        Assert.True(joinBtn.Enabled);
    }

    [Fact]
    public void LobbyDialog_RequestStopClosesDialogOnServerDisconnect()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var ex = Record.Exception(() => dlg.RequestStop());
        Assert.Null(ex);
    }

    [Fact]
    public void MainMenuDialog_UpdatesLobbyButtonAndStatusWhenServerReconnects()
    {
        var dlg = TuiDialogs.CreateMainMenuDialog(
            isOnlineConnected: false,
            _ => { },
            out var setOnlineStatus);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var enterLobbyBtn = dlg.SubViews.OfType<Button>().First(b => b.Text.Contains("Enter Lobby"));
        Assert.False(enterLobbyBtn.Enabled);
        Assert.Contains("Unavailable", app.Driver.ToString()!);

        setOnlineStatus(true);
        app.LayoutAndDraw(true);
        Assert.True(enterLobbyBtn.Enabled);
        Assert.Contains("Server status: 🔌 Online", app.Driver.ToString()!);

        setOnlineStatus(false);
        app.LayoutAndDraw(true);
        Assert.False(enterLobbyBtn.Enabled);
        Assert.Contains("Server status: ⏳ Unavailable", app.Driver.ToString()!);
    }

    [Fact]
    public void CreateRoom_CounterLabelsDoNotIncludeInlineArrows()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var createBtn = FindBtn(dlg, "Create Room");
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);

        var screen = app.Driver.ToString()!;
        Assert.DoesNotContain("(←/→)", screen);
        Assert.Contains("Max players:    [4]", screen);
        Assert.Contains("Bot opponents:  [1]", screen);
        Assert.Contains("Min rank:       [0]", screen);
    }

    [Fact]
    public void CreateRoom_AwaitingPlayers_ShowsGreenReadyTicks_AndCountMeInButton()
    {
        var readyCalls = 0;
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Alice",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _,
            out var showRoom,
            onReady: () => readyCalls++);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        showRoom("Brad's Room", 3, [("Brad", true), ("Del-boy", true), ("Alice", false)], null);
        app.LayoutAndDraw(true);

        var screen = app.Driver.ToString()!;
        Assert.Contains("✓ Brad", screen);
        Assert.Contains("✓ Del-boy", screen);
        Assert.DoesNotContain("✓ Alice", screen);
        Assert.Contains("Alice", screen);

        var readyBtn = FindBtn(dlg, "Count me in!");
        Assert.True(readyBtn.Visible);
        readyBtn.NewKeyDownEvent(Key.Enter);
        Assert.Equal(1, readyCalls);
        Assert.False(readyBtn.Enabled);
    }

    [Fact]
    public void AwaitingPlayers_PositionsWaitingLineRightAfterLastPlayer_AndShowsCountMeInForJoiner()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _,
            out var showRoom);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        showRoom("Room of Doom", 5, [("Brad", true), ("Arthur", true), ("Brad (me)", false)], null);
        app.LayoutAndDraw(true);

        var awaitingPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<View>().SelectMany(sv => sv.SubViews.OfType<Label>()).Any(l => l.Text.Contains("Awaiting players in")));
        var waitingLbl = awaitingPanel.SubViews.OfType<Label>().First(l => l.Text.Contains("Waiting for"));
        // Waiting label should be dynamically positioned below the last player row (not hardcoded at Y=14)
        Assert.True(waitingLbl.Frame.Y < 14);
        Assert.True(FindBtn(dlg, "Count me in!").Visible);
    }

    [Fact]
    public void AwaitingPlayers_NoGapBetweenBackAndCountMeInButtons()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _,
            out var showRoom);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        showRoom("Room of Doom", 5, [("Brad", true), ("Brad (me)", false)], null);
        app.LayoutAndDraw(true);

        var backBtn = FindBtn(dlg, "Back");
        var readyBtn = FindBtn(dlg, "Count me in!");
        var gap = readyBtn.Frame.X - (backBtn.Frame.X + backBtn.Frame.Width);
        Assert.InRange(gap, 0, 2);
    }

    [Fact]
    public void LobbyDialog_NoGapBetweenVisibleButtons()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var createBtn = FindBtn(dlg, "Create Room");
        var joinBtn = FindBtn(dlg, "Join Room");
        var gap = joinBtn.Frame.X - (createBtn.Frame.X + createBtn.Frame.Width);
        Assert.InRange(gap, 0, 2);
    }

    [Fact]
    public void CreateRoom_AdjustsCountersCyclesBotsTogglesRulesAndSavesOnlineSettings()
    {
        TuiDialogs.OnlineRoomSettings? saved = null;
        var created = new List<(string Name, int Max, int Bots, int MinRank)>();
        var leftCount = 0;

        var initial = new TuiDialogs.GameSettings(
            OnlineRoom: new TuiDialogs.OnlineRoomSettings(
                RoomName: "Saved Room",
                MaxPlayers: 3,
                BotCount: 2,
                MinRank: 200,
                AuctionOnDecline: true,
                DoubleGoOnLanding: false,
                FreeParkingPot: true,
                BotPersonas: ["Del-boy", "MrBean"]));

        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (n, m, b, r) => created.Add((n, m, b, r)),
            onJoinRoom: _ => { },
            out _,
            out _,
            out _,
            initialSettings: initial,
            onSaveOnlineSettings: s => saved = s,
            onLeaveRoom: () => leftCount++);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var createBtn = FindBtn(dlg, "Create Room");
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);

        var createPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<TextField>().Any());
        var roomNameInput = createPanel.SubViews.OfType<TextField>().First();
        Assert.Equal("Saved Room", roomNameInput.Text);

        var labels = createPanel.SubViews.OfType<Label>().ToList();
        var maxLbl = labels.First(l => l.Text.StartsWith("Max players:"));
        var botLbl = labels.First(l => l.Text.StartsWith("Bot opponents:"));
        var rankLbl = labels.First(l => l.Text.StartsWith("Min rank:"));
        var auctionLbl = labels.First(l => l.Text.Contains("Auction on decline"));
        var doubleGoLbl = labels.First(l => l.Text.Contains("Double GO on landing"));
        var freeParkingLbl = labels.First(l => l.Text.Contains("Free Parking pot"));

        // Adjust max players up then down to 2 (clamps botCount to 1)
        maxLbl.NewKeyDownEvent(Key.CursorRight);
        Assert.Contains("[4]", maxLbl.Text);
        maxLbl.NewKeyDownEvent(Key.CursorLeft);
        maxLbl.NewKeyDownEvent(Key.CursorLeft);
        Assert.Contains("[2]", maxLbl.Text);
        Assert.Contains("[1]", botLbl.Text);

        // Increase max back to 4 and adjust bots
        maxLbl.NewKeyDownEvent(Key.CursorRight);
        maxLbl.NewKeyDownEvent(Key.CursorRight);
        botLbl.NewKeyDownEvent(Key.CursorLeft);
        Assert.Contains("[0]", botLbl.Text);
        botLbl.NewKeyDownEvent(Key.CursorRight);
        Assert.Contains("[1]", botLbl.Text);

        // Adjust min rank
        rankLbl.NewKeyDownEvent(Key.CursorRight);
        Assert.Contains("[300]", rankLbl.Text);
        rankLbl.NewKeyDownEvent(Key.CursorLeft);
        Assert.Contains("[200]", rankLbl.Text);

        // Toggle house rules
        auctionLbl.NewKeyDownEvent(Key.Space);
        doubleGoLbl.NewKeyDownEvent(Key.Space);
        freeParkingLbl.NewKeyDownEvent(Key.Space);

        // Cycle Bot 1 persona
        var botRows = createPanel.SubViews.OfType<View>().First(v => v.SubViews.OfType<Label>().Any(l => l.Text.Contains("Bot 1:")));
        var bot1Row = botRows.SubViews.OfType<Label>().First(l => l.Text.Contains("Bot 1:"));
        var beforeBot = bot1Row.Text;
        bot1Row.NewKeyDownEvent(Key.CursorRight);
        Assert.NotEqual(beforeBot, bot1Row.Text);
        bot1Row.NewKeyDownEvent(Key.CursorLeft);
        Assert.Equal(beforeBot, bot1Row.Text);
        bot1Row.NewKeyDownEvent(Key.Space);
        Assert.NotEqual(beforeBot, bot1Row.Text);

        // Submit Create -> invokes onSaveOnlineSettings & onCreateRoom
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);
        Assert.NotNull(saved);
        Assert.Equal("Saved Room", saved!.RoomName);
        Assert.Equal(4, saved.MaxPlayers);
        Assert.Equal(1, saved.BotCount);
        Assert.Equal(200, saved.MinRank);
        Assert.False(saved.AuctionOnDecline);
        Assert.True(saved.DoubleGoOnLanding);
        Assert.False(saved.FreeParkingPot);
        Assert.Single(created);

        // Back from Awaiting Players invokes onLeaveRoom
        var backBtn = FindBtn(dlg, "Back");
        backBtn.NewKeyDownEvent(Key.Enter);
        Assert.Equal(1, leftCount);
    }

    [Fact]
    public void LobbyDialog_EscStepsBackAndChatInputEnterSendsMessage()
    {
        var sent = new List<string>();
        var leftCount = 0;

        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: msg => sent.Add(msg),
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out _,
            out _,
            onLeaveRoom: () => leftCount++);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var lobbyPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<ListView>().Any());
        var chatInput = lobbyPanel.SubViews.OfType<TextField>().First();
        chatInput.Text = "  hi all  ";
        chatInput.NewKeyDownEvent(Key.Enter);
        Assert.Equal(["hi all"], sent);
        Assert.Equal("", chatInput.Text);

        // Create Room -> Esc returns to Lobby
        var createBtn = FindBtn(dlg, "Create Room");
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);
        dlg.NewKeyDownEvent(Key.Esc);
        app.LayoutAndDraw(true);
        Assert.True(lobbyPanel.Visible);

        // Create Room -> Submit -> Esc leaves room & returns to Lobby
        createBtn.NewKeyDownEvent(Key.Enter);
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);
        dlg.NewKeyDownEvent(Key.Esc);
        app.LayoutAndDraw(true);
        Assert.Equal(1, leftCount);
        Assert.True(lobbyPanel.Visible);
    }

    [Fact]
    public void CreateRoom_CoversBoundaryClampingStandardRulesAndBackEscFromLobby()
    {
        var created = new List<(string Name, int Max, int Bots, int MinRank)>();
        var leftCount = 0;

        var initial = new TuiDialogs.GameSettings(
            OnlineRoom: new TuiDialogs.OnlineRoomSettings(
                RoomName: "",
                MaxPlayers: 2,
                BotCount: 0,
                MinRank: 0,
                AuctionOnDecline: false,
                DoubleGoOnLanding: false,
                FreeParkingPot: false));

        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (n, m, b, r) => created.Add((n, m, b, r)),
            onJoinRoom: _ => { },
            out _,
            out _,
            out _,
            initialSettings: initial,
            onLeaveRoom: () => leftCount++);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var lobbyPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<ListView>().Any());
        var createBtn = FindBtn(dlg, "Create Room");
        var backBtn = FindBtn(dlg, "Back");

        // Enter Create Room
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);
        var createPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<TextField>().Any());
        var labels = createPanel.SubViews.OfType<Label>().ToList();
        var maxLbl = labels.First(l => l.Text.StartsWith("Max players:"));
        var botLbl = labels.First(l => l.Text.StartsWith("Bot opponents:"));
        var rankLbl = labels.First(l => l.Text.StartsWith("Min rank:"));

        // Clamp at lower bounds
        maxLbl.NewKeyDownEvent(Key.CursorLeft);
        Assert.Contains("[2]", maxLbl.Text);
        botLbl.NewKeyDownEvent(Key.CursorLeft);
        Assert.Contains("[0]", botLbl.Text);
        rankLbl.NewKeyDownEvent(Key.CursorLeft);
        Assert.Contains("[0]", rankLbl.Text);

        // Clamp max at upper bound 5, bots at 4
        for (var i = 0; i < 6; i++) maxLbl.NewKeyDownEvent(Key.CursorRight);
        Assert.Contains("[5]", maxLbl.Text);
        for (var i = 0; i < 6; i++) botLbl.NewKeyDownEvent(Key.CursorRight);
        Assert.Contains("[4]", botLbl.Text);

        // Back from Create Room returns to Lobby without invoking onLeaveRoom
        backBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);
        Assert.True(lobbyPanel.Visible);
        Assert.Equal(0, leftCount);

        // Enter Create Room, clear name, submit -> defaults to "Brad's Room" and shows Standard rules
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);
        createPanel.SubViews.OfType<TextField>().First().Text = "   ";
        createBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);
        Assert.Single(created);
        Assert.Equal(("Brad's Room", 5, 4, 0), created[0]);
        Assert.Contains("Standard rules", app.Driver.ToString()!);

        // Return to Lobby, then Back and Esc from Lobby don't throw
        backBtn.NewKeyDownEvent(Key.Enter);
        app.LayoutAndDraw(true);
        Assert.Equal(1, leftCount);
        Assert.Null(Record.Exception(() => backBtn.NewKeyDownEvent(Key.Enter)));
        Assert.Null(Record.Exception(() => dlg.NewKeyDownEvent(Key.Esc)));
    }

    [Fact]
    public void LobbyDialog_RightAlignsOwnChatMessages()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out var appendChat);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        appendChat("Alice: Hello!");
        appendChat("Brad: Hi Alice!");
        app.LayoutAndDraw(true);

        var lobbyPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<ListView>().Any());
        var chatList = lobbyPanel.SubViews.OfType<ListView>().ElementAt(2);
        var items = chatList.Source!.ToList().Cast<string>().ToList();

        Assert.Equal("Alice: Hello!", items[0]);
        Assert.StartsWith(" ", items[1]);
        Assert.EndsWith("Brad: Hi Alice!", items[1]);
    }

    [Fact]
    public void LobbyDialog_PlacesButtonsAboveChatAndResizesLists()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out var updateLobby,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        updateLobby(["Brad", "Alice", "Bob"], [("r1", "Room 1")]);
        app.LayoutAndDraw(true);

        Assert.Empty(dlg.Buttons);
        var lobbyPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<ListView>().Any());
        var usersList = lobbyPanel.SubViews.OfType<ListView>().ElementAt(0);
        var roomsList = lobbyPanel.SubViews.OfType<ListView>().ElementAt(1);
        var chatLbl = lobbyPanel.SubViews.OfType<Label>().First(l => l.Text == "Lobby chat:");
        var actionRow = lobbyPanel.SubViews.OfType<View>().First(v => v.SubViews.OfType<Button>().Any(b => b.Text.Contains("Create Room")));

        Assert.Equal(3, usersList.Frame.Height);
        Assert.Equal(3, roomsList.Frame.Height);
        Assert.True(actionRow.Frame.Y < chatLbl.Frame.Y);

        var joinBtn = actionRow.SubViews.OfType<Button>().First(b => b.Text.Contains("Join Room"));
        Assert.True(joinBtn.Frame.X + joinBtn.Frame.Width >= actionRow.Frame.Width - 2);

        var chatInput = lobbyPanel.SubViews.OfType<TextField>().First();
        var sendBtn = lobbyPanel.SubViews.OfType<Button>().First(b => b.Text.Contains("Send"));
        Assert.Equal(sendBtn.Frame.X, chatInput.Frame.X + chatInput.Frame.Width);
    }

    [Fact]
    public void LobbyDialog_LabelsOwnChatAsMeWhenDisplayNameDuplicated()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out var updateLobby,
            out var appendChat);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Two Brads online -> my chat line gets "(me)" label
        updateLobby(["Brad (me)", "Brad"], []);
        appendChat("Brad: Hello!");
        app.LayoutAndDraw(true);

        var lobbyPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<ListView>().Any());
        var chatList = lobbyPanel.SubViews.OfType<ListView>().ElementAt(2);
        var items = chatList.Source!.ToList().Cast<string>().ToList();
        Assert.EndsWith("Brad (me): Hello!", items[0]);
    }

    [Fact]
    public void LobbyDialog_ChatListAlignedWithInputAndShowsItalicPlaceholder()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out var appendChat);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        var lobbyPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<ListView>().Any());
        var chatList = lobbyPanel.SubViews.OfType<ListView>().ElementAt(2);
        var chatInput = lobbyPanel.SubViews.OfType<TextField>().First();

        Assert.Equal(chatInput.Frame.X, chatList.Frame.X);
        Assert.Contains("new messages appear here...", app.Driver.ToString()!);

        appendChat("Alice: First!");
        app.LayoutAndDraw(true);
        Assert.DoesNotContain("new messages appear here...", app.Driver.ToString()!);
        Assert.Contains("Alice: First!", app.Driver.ToString()!);
    }

    [Fact]
    public void LobbyDialog_RoomsListShowsItalicPlaceholderWhenEmpty()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out var updateLobby,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        Assert.Contains("New rooms appear here...", app.Driver.ToString()!);

        updateLobby(["Brad"], [("r1", "Friday (1/4)")]);
        app.LayoutAndDraw(true);
        Assert.DoesNotContain("New rooms appear here...", app.Driver.ToString()!);
        Assert.Contains("Friday (1/4)", app.Driver.ToString()!);

        updateLobby(["Brad"], []);
        app.LayoutAndDraw(true);
        Assert.Contains("New rooms appear here...", app.Driver.ToString()!);
    }

    [Fact]
    public void FormatChatLine_AlignsOnlyOwnMessagesRightAndLabelsMeWhenDuplicated()
    {
        // Other player with SAME name -> left-aligned, no (me)
        Assert.Equal("Brad: Hey", TuiDialogs.FormatChatLine("Brad", "Hey", isOwn: false, hasDuplicateSelf: true, width: 40));

        // Own message with duplicate name -> right-aligned, with (me)
        var ownDup = TuiDialogs.FormatChatLine("Brad", "Hi", isOwn: true, hasDuplicateSelf: true, width: 40);
        Assert.Equal(40, ownDup.Length);
        Assert.EndsWith("Brad (me): Hi", ownDup);

        // Own message with unique name -> right-aligned, no (me)
        var ownUnique = TuiDialogs.FormatChatLine("Brad", "Yo", isOwn: true, hasDuplicateSelf: false, width: 40);
        Assert.Equal(40, ownUnique.Length);
        Assert.EndsWith("Brad: Yo", ownUnique);
    }

    [Fact]
    public void LobbyDialog_RealignsOwnChatMessagesOnResize()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out _,
            out var appendChat);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        appendChat("Brad: Hello!");
        app.LayoutAndDraw(true);

        var lobbyPanel = dlg.SubViews.OfType<View>().First(v => v.Visible && v.SubViews.OfType<ListView>().Any());
        var chatList = lobbyPanel.SubViews.OfType<ListView>().ElementAt(2);
        var wideItem = (string)chatList.Source!.ToList()[0]!;
        Assert.EndsWith("Brad: Hello!", wideItem);

        // Shrink dialog width and re-layout -> own message re-pads to narrower width (not clipped)
        dlg.Width = 50;
        app.LayoutAndDraw(true);
        var narrowItem = (string)chatList.Source!.ToList()[0]!;
        Assert.EndsWith("Brad: Hello!", narrowItem);
        Assert.True(narrowItem.Length < wideItem.Length);
    }

    [Fact]
    public void LobbyDialog_AnnouncesUserJoinsAndLeavesInChat()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out var updateLobby,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Initial snapshot should NOT announce existing players
        updateLobby(["Brad"], []);
        app.LayoutAndDraw(true);
        Assert.DoesNotContain("* Brad joined", app.Driver.ToString()!);

        // Alice arrives
        updateLobby(["Brad", "Alice"], []);
        app.LayoutAndDraw(true);
        Assert.Contains("* Alice joined", app.Driver.ToString()!);

        // Alice leaves
        updateLobby(["Brad"], []);
        app.LayoutAndDraw(true);
        Assert.Contains("* Alice left", app.Driver.ToString()!);
    }

    [Fact]
    public void LobbyDialog_DoesNotAnnounceSelfWhenRenamedToMe()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out var updateLobby,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Initial snapshot: only me
        updateLobby(["Brad"], []);
        app.LayoutAndDraw(true);

        // Second Brad joins -> my entry becomes "Brad (me)"
        updateLobby(["Brad (me)", "Brad"], []);
        app.LayoutAndDraw(true);

        var screen = app.Driver.ToString()!;
        Assert.DoesNotContain("* Brad (me) joined", screen);
        Assert.DoesNotContain("* Brad left", screen);
        Assert.Contains("* Brad joined", screen);
    }

    [Fact]
    public void LobbyDialog_AnnouncesRoomCreationAndRemovalInChat()
    {
        var dlg = TuiDialogs.CreateLobbyDialog(
            "Brad",
            onSendChat: _ => { },
            onCreateRoom: (_, _, _, _) => { },
            onJoinRoom: _ => { },
            out var updateLobby,
            out _);

        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(dlg);
        app.Driver!.SetScreenSize(100, 30);
        app.LayoutAndDraw(true);

        // Initial snapshot does not announce existing rooms
        updateLobby(["Brad"], [("r1", "Existing (1/4)")]);
        app.LayoutAndDraw(true);
        Assert.DoesNotContain("* Room 'Existing' created", app.Driver.ToString()!);

        // New room created
        updateLobby(["Brad"], [("r1", "Existing (1/4)"), ("r2", "Friday Night (1/4)")]);
        app.LayoutAndDraw(true);
        Assert.Contains("* Room 'Friday Night' created", app.Driver.ToString()!);

        // Room removed
        updateLobby(["Brad"], [("r2", "Friday Night (1/4)")]);
        app.LayoutAndDraw(true);
        Assert.Contains("* Room 'Existing' closed", app.Driver.ToString()!);
    }
}
