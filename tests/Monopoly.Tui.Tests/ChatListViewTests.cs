using System.Collections.ObjectModel;
using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Views;

namespace Monopoly.Tui.Tests;

public sealed class ChatListViewTests
{
    [Fact]
    public void ChatListView_RendersEmptySystemPrefixOwnPlainAndScrolledLines()
    {
        var win = new Window { Width = 22, Height = 5 };
        var list = new ChatListView { X = 0, Y = 0, Width = 20, Height = 3 };
        win.Add(list);
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(win);
        app.Driver!.SetScreenSize(25, 5);
        app.LayoutAndDraw(true);

        // Null / empty source does not throw
        list.SetSource(new ObservableCollection<string>([]));
        app.LayoutAndDraw(true);

        // Placeholder, system notice, long line truncation, sender prefix, right-aligned own, plain text
        list.SetSource(new ObservableCollection<string>([
            "new messages appear here...",
            "* Alice joined the lobby now",
            "Plain line without colon here",
            "Alice: A very long message body",
            "     Brad: Hi",
        ]));
        app.LayoutAndDraw(true);

        var screen = app.Driver.ToString()!;
        Assert.Contains("Alice:", screen);
        Assert.Contains("Brad:", screen);
        Assert.Contains("…", screen);
        Assert.DoesNotContain("new messages appear", screen);
    }

    [Fact]
    public void ChatListView_RendersRoomNamesInSystemNotices()
    {
        var win = new Window { Width = 44, Height = 5 };
        var list = new ChatListView { X = 0, Y = 0, Width = 42, Height = 3 };
        win.Add(list);
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        app.Begin(win);
        app.Driver!.SetScreenSize(50, 8);

        list.SetSource(new ObservableCollection<string>([
            "* Room 'Friday Night' created",
            "* Room 'Old Room' closed",
        ]));
        app.LayoutAndDraw(true);

        var screen = app.Driver.ToString()!;
        Assert.Contains("Friday Night", screen);
        Assert.Contains("Old Room", screen);
    }
}
