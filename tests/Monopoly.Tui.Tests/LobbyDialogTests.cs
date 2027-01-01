using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Input;
using Terminal.Gui.Views;

namespace Monopoly.Tui.Tests;

public sealed class LobbyDialogTests
{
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
        var chatInput = dlg.SubViews.OfType<TextField>().Single();
        var sendBtn = dlg.SubViews.OfType<Button>().First(b => b.Text.Contains("Send"));
        chatInput.Text = "   ";
        sendBtn.NewKeyDownEvent(Key.Enter);
        Assert.Empty(sentChats);

        // Valid chat trimmed and sent
        chatInput.Text = "  gg wp  ";
        sendBtn.NewKeyDownEvent(Key.Enter);
        Assert.Equal(["gg wp"], sentChats);
        Assert.Equal("", chatInput.Text);

        // Create Room
        var createBtn = dlg.Buttons.First(b => b.Text.Contains("Create Room"));
        createBtn.NewKeyDownEvent(Key.Enter);
        Assert.Single(created);
        Assert.Equal(("Brad's Room", 4, 0, 0), created[0]);

        // Join Room uses selected room ID
        var roomsList = dlg.SubViews.OfType<ListView>().ElementAt(1);
        roomsList.SelectedItem = 1;
        var joinBtn = dlg.Buttons.First(b => b.Text.Contains("Join Room"));
        joinBtn.NewKeyDownEvent(Key.Enter);
        Assert.Equal(["r2"], joined);

        // Chat caps at 50 entries
        for (var i = 0; i < 60; i++)
            appendChat($"msg-{i}");
        var chatList = dlg.SubViews.OfType<ListView>().ElementAt(2);
        Assert.Equal(50, chatList.Source!.Count);
    }
}
