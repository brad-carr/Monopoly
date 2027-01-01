using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{
    public static Dialog CreateLobbyDialog(
        string playerName,
        Action<string> onSendChat,
        Action<string, int, int, int> onCreateRoom,
        Action<string> onJoinRoom,
        out Action<IReadOnlyList<string>, IReadOnlyList<(string RoomId, string Summary)>> updateLobby,
        out Action<string> appendChat,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        GameSettings? initialSettings = null,
        Action<OnlineRoomSettings>? onSaveOnlineSettings = null,
        Action? onReady = null,
        Action? onLeaveRoom = null) =>
        CreateLobbyDialog(
            playerName,
            onSendChat,
            onCreateRoom,
            onJoinRoom,
            out updateLobby,
            out appendChat,
            out _,
            scheme,
            minTop,
            initialSettings,
            onSaveOnlineSettings);

    public static Dialog CreateLobbyDialog(
        string playerName,
        Action<string> onSendChat,
        Action<string, int, int, int> onCreateRoom,
        Action<string> onJoinRoom,
        out Action<IReadOnlyList<string>, IReadOnlyList<(string RoomId, string Summary)>> updateLobby,
        out Action<string> appendChat,
        out Action<string, int, IReadOnlyList<(string Name, bool IsReady)>, DateTimeOffset?> showRoom,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        GameSettings? initialSettings = null,
        Action<OnlineRoomSettings>? onSaveOnlineSettings = null,
        Action? onReady = null,
        Action? onLeaveRoom = null)
    {
        var dialog = new Dialog
        {
            Title = $" Online Lobby — {playerName} ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 76,
            Height = 23,
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var breadcrumbLbl = new Label { X = 1, Y = 0, Width = Dim.Fill(1), Height = 1, Text = "Lobby", Visible = false };
        var lobbyPanel = new View { X = 0, Y = 1, Width = Dim.Fill(), Height = 19, CanFocus = true };
        var createPanel = new View { X = 0, Y = 1, Width = Dim.Fill(), Height = 19, Visible = false, CanFocus = true };
        var awaitingPanel = new View { X = 0, Y = 1, Width = Dim.Fill(), Height = 19, Visible = false, CanFocus = true };
        var awaitingTitleLbl = new Label { X = 1, Y = 1, Width = Dim.Fill(1), Height = 1, Text = "Awaiting players..." };
        var awaitingDetails = new View { X = 1, Y = 3, Width = Dim.Fill(1), Height = 10 };
        var awaitingCountdownLbl = new Label { X = 1, Y = 14, Width = Dim.Fill(1), Height = 1, Text = "" };
        awaitingPanel.Add(awaitingTitleLbl, awaitingDetails, awaitingCountdownLbl);

        var headerBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
        var headerScheme = new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Gold, headerBg, Terminal.Gui.Drawing.TextStyle.Bold));
        var usersLbl = new Label { X = 1, Y = 0, Width = 24, Height = 1, Text = "Online players:" };
        usersLbl.SetScheme(headerScheme);
        var usersList = new ListView { X = 1, Y = 1, Width = 24, Height = 8 };
        var roomsLbl = new Label { X = 27, Y = 0, Width = Dim.Fill(1), Height = 1, Text = "Rooms:" };
        roomsLbl.SetScheme(headerScheme);
        var roomsList = new ListView { X = 27, Y = 1, Width = Dim.Fill(1), Height = 8 };
        var chatLbl = new Label { X = 1, Y = 10, Width = Dim.Fill(1), Height = 1, Text = "Lobby chat:" };
        chatLbl.SetScheme(headerScheme);
        var chatList = new ListView { X = 1, Y = 11, Width = Dim.Fill(1), Height = 5 };
        var chatInput = new TextField { X = 1, Y = 17, Width = Dim.Fill(12), Height = 1 };
        var sendBtn = new Button { X = Pos.Right(chatInput) + 1, Y = 17, Text = "Send" };

        var roomIds = new List<string>();
        var chatLines = new List<string>();

        Button? joinBtn = null;
        void UpdateJoinEnabled()
        {
            if (joinBtn is null) return;
            joinBtn.Enabled = roomsList.SelectedItem is { } sel && sel >= 0 && sel < roomIds.Count;
            joinBtn.SetNeedsDraw();
        }
        roomsList.ValueChanged += (_, _) => UpdateJoinEnabled();

        updateLobby = (users, rooms) =>
        {
            usersList.SetSource(new System.Collections.ObjectModel.ObservableCollection<string>(users));
            roomIds.Clear();
            var roomLabels = new List<string>();
            foreach (var (id, summary) in rooms)
            {
                roomIds.Add(id);
                roomLabels.Add(summary);
            }
            roomsList.SetSource(new System.Collections.ObjectModel.ObservableCollection<string>(roomLabels));
            var visibleRows = Math.Clamp(Math.Max(users.Count, rooms.Count), 1, 8);
            var chatHeaderY = 1 + visibleRows + 1;
            chatLbl.Y = chatHeaderY;
            chatList.Y = chatHeaderY + 1;
            chatList.Height = Math.Max(2, 16 - (chatHeaderY + 1));
            lobbyPanel.SetNeedsLayout();
            usersList.SetNeedsDraw();
            roomsList.SetNeedsDraw();
            chatLbl.SetNeedsDraw();
            chatList.SetNeedsDraw();
            UpdateJoinEnabled();
        };

        appendChat = line =>
        {
            chatLines.Add(line);
            if (chatLines.Count > 50) chatLines.RemoveAt(0);
            chatList.SetSource(new System.Collections.ObjectModel.ObservableCollection<string>(chatLines));
            chatList.SelectedItem = Math.Max(0, chatLines.Count - 1);
            chatList.SetNeedsDraw();
        };

        void DoSend()
        {
            var text = chatInput.Text?.ToString()?.Trim();
            if (string.IsNullOrEmpty(text)) return;
            chatInput.Text = "";
            onSendChat(text);
        }

        sendBtn.Accepting += (_, e) => { DoSend(); e.Handled = true; };
        chatInput.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Enter)
            {
                DoSend();
                e.Handled = true;
            }
        };

        roomsList.Accepting += (_, e) =>
        {
            var idx = roomsList.SelectedItem ?? -1;
            if (idx >= 0 && idx < roomIds.Count)
            {
                onJoinRoom(roomIds[idx]);
                e.Handled = true;
            }
        };

        lobbyPanel.Add(usersLbl, usersList, roomsLbl, roomsList, chatLbl, chatList, chatInput, sendBtn);

        // Embedded Create Room step (reuses BotPersonaRoster)
        var onlineInitial = initialSettings?.OnlineRoom;
        var roomNameLbl = new Label { X = 1, Y = 1, Width = 14, Height = 1, Text = "Room name:" };
        var roomNameInput = new TextField
        {
            X = 16,
            Y = 1,
            Width = 30,
            Text = !string.IsNullOrWhiteSpace(onlineInitial?.RoomName) ? onlineInitial.RoomName : $"{playerName}'s Room",
        };
        var maxPlayers = onlineInitial is not null ? Math.Clamp(onlineInitial.MaxPlayers, 2, 5) : 4;
        var botCount = onlineInitial is not null ? Math.Clamp(onlineInitial.BotCount, 0, maxPlayers - 1) : 1;
        var minRank = onlineInitial is not null ? Math.Max(0, onlineInitial.MinRank) : 0;
        var auctionOnDecline = onlineInitial?.AuctionOnDecline ?? initialSettings?.AuctionOnDecline ?? false;
        var doubleGoOnLanding = onlineInitial?.DoubleGoOnLanding ?? initialSettings?.DoubleGoOnLanding ?? false;
        var freeParkingPot = onlineInitial?.FreeParkingPot ?? initialSettings?.FreeParkingPot ?? true;
        var selectedBots = new[] { 0, 1, 2, 3 };
        if (onlineInitial?.BotPersonas is { Length: > 0 } savedBots)
        {
            for (var i = 0; i < Math.Min(selectedBots.Length, savedBots.Length); i++)
            {
                var found = Array.FindIndex(BotPersonaRoster, p => string.Equals(p.Name, savedBots[i], StringComparison.OrdinalIgnoreCase));
                if (found >= 0) selectedBots[i] = found;
            }
        }

        var maxLbl = new Label { X = 1, Y = 3, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var botLbl = new Label { X = 1, Y = 4, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var rankLbl = new Label { X = 1, Y = 5, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var auctionLbl = new Label { X = 1, Y = 7, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var doubleGoLbl = new Label { X = 1, Y = 8, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var freeParkingLbl = new Label { X = 1, Y = 9, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var botRows = new View { X = 1, Y = 11, Width = Dim.Fill(1), Height = 4, CanFocus = true };
        var hintContainer = new View { X = 1, Y = 15, Width = Dim.Fill(1), Height = 1 };

        void SetCreateHint(string key, string desc)
        {
            var curBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
            SetColoredHint(
                hintContainer,
                curBg,
                (key, MonopolyTheme.Gold),
                (desc, Terminal.Gui.Drawing.Color.Gray));
        }

        SetCreateHint("Type", " room name");
        roomNameInput.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("Type", " room name"); };
        maxLbl.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("←/→", " adjust"); };
        botLbl.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("←/→", " adjust"); };
        rankLbl.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("←/→", " adjust"); };
        auctionLbl.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("Space", " toggle"); };
        doubleGoLbl.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("Space", " toggle"); };
        freeParkingLbl.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("Space", " toggle"); };

        void RebuildCreateBots()
        {
            botRows.RemoveAll();
            var styleBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
            for (var i = 0; i < botCount; i++)
            {
                var idx = i;
                var row = new Label { X = 0, Y = i, Width = 26, Height = 1, CanFocus = true };
                var styleLbl = CreateBotPersonaStyleLabel(26, i, styleBg);
                void UpdateRow()
                {
                    var p = BotPersonaRoster[selectedBots[idx]];
                    row.Text = $"Bot {idx + 1}: [{p.Name,-16}]";
                    styleLbl.Text = $" - {p.Style}";
                    row.SetNeedsDraw();
                    styleLbl.SetNeedsDraw();
                }
                UpdateRow();
                row.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("←/→", " cycle bot"); };
                row.KeyDown += (_, e) =>
                {
                    if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
                    {
                        selectedBots[idx] = (selectedBots[idx] - 1 + BotPersonaRoster.Length) % BotPersonaRoster.Length;
                        UpdateRow();
                        e.Handled = true;
                    }
                    else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight || e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                    {
                        selectedBots[idx] = (selectedBots[idx] + 1) % BotPersonaRoster.Length;
                        UpdateRow();
                        e.Handled = true;
                    }
                };
                botRows.Add(row, styleLbl);
            }
            hintContainer.Y = 11 + botCount + 1;
            botRows.SetNeedsLayout();
            hintContainer.SetNeedsLayout();
        }

        void RefreshCreate()
        {
            maxLbl.Text = $"Max players:    [{maxPlayers}]";
            botLbl.Text = $"Bot opponents:  [{botCount}]";
            rankLbl.Text = $"Min rank:       [{minRank}]";
            auctionLbl.Text = FormatRuleToggle(auctionOnDecline, "Auction on decline");
            doubleGoLbl.Text = FormatRuleToggle(doubleGoOnLanding, "Double GO on landing (£400)");
            freeParkingLbl.Text = FormatRuleToggle(freeParkingPot, "Free Parking pot");
            maxLbl.SetNeedsDraw();
            botLbl.SetNeedsDraw();
            rankLbl.SetNeedsDraw();
            auctionLbl.SetNeedsDraw();
            doubleGoLbl.SetNeedsDraw();
            freeParkingLbl.SetNeedsDraw();
            RebuildCreateBots();
        }

        WireRuleToggle(auctionLbl, () => { auctionOnDecline = !auctionOnDecline; RefreshCreate(); });
        WireRuleToggle(doubleGoLbl, () => { doubleGoOnLanding = !doubleGoOnLanding; RefreshCreate(); });
        WireRuleToggle(freeParkingLbl, () => { freeParkingPot = !freeParkingPot; RefreshCreate(); });

        maxLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft && maxPlayers > 2)
            {
                maxPlayers--;
                if (botCount >= maxPlayers) botCount = maxPlayers - 1;
                RefreshCreate();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight && maxPlayers < 5)
            {
                maxPlayers++;
                RefreshCreate();
                e.Handled = true;
            }
        };
        botLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft && botCount > 0)
            {
                botCount--;
                RefreshCreate();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight && botCount < maxPlayers - 1)
            {
                botCount++;
                RefreshCreate();
                e.Handled = true;
            }
        };
        rankLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft && minRank > 0)
            {
                minRank = Math.Max(0, minRank - 100);
                RefreshCreate();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight)
            {
                minRank += 100;
                RefreshCreate();
                e.Handled = true;
            }
        };

        RefreshCreate();
        createPanel.Add(roomNameLbl, roomNameInput, maxLbl, botLbl, rankLbl, auctionLbl, doubleGoLbl, freeParkingLbl, botRows, hintContainer);
        dialog.Add(breadcrumbLbl, lobbyPanel, createPanel, awaitingPanel);

        var step = 0; // 0 = Lobby, 1 = Create Room, 2 = Awaiting Players
        var backBtn = new Button { Text = "Back" };
        var createBtn = new Button { Text = "Create Room" };
        var readyBtn = new Button { Text = "Count me in!", Visible = false };
        readyBtn.Accepting += (_, e) =>
        {
            readyBtn.Enabled = false;
            readyBtn.SetNeedsDraw();
            onReady?.Invoke();
            e.Handled = true;
        };
        joinBtn = new Button { Text = "Join Room", IsDefault = true, Enabled = false };

        var isHost = false;
        void SetStep(int nextStep)
        {
            step = nextStep;
            if (step == 0) { isHost = false; readyBtn.Enabled = true; }
            lobbyPanel.Visible = step == 0;
            createPanel.Visible = step == 1;
            awaitingPanel.Visible = step == 2;
            breadcrumbLbl.Visible = step > 0;
            breadcrumbLbl.Text = step switch
            {
                1 => "Lobby  ▸  Create Room",
                2 => "Lobby  ▸  Create Room  ▸  Awaiting Players",
                _ => "Lobby",
            };
            createBtn.Visible = step < 2;
            createBtn.Text = step == 1 ? "Create" : "Create Room";
            createBtn.IsDefault = step == 1;
            readyBtn.Visible = step == 2 && !isHost;
            readyBtn.IsDefault = step == 2 && !isHost;
            joinBtn.Visible = step == 0;
            joinBtn.IsDefault = step == 0;
            dialog.Buttons = step switch
            {
                0 => [backBtn, createBtn, joinBtn],
                1 => [backBtn, createBtn],
                2 when !isHost => [backBtn, readyBtn],
                _ => [backBtn],
            };
            breadcrumbLbl.SetNeedsDraw();
            dialog.SetNeedsLayout();
            if (step == 1) createBtn.SetFocus();
            else if (step == 2) (readyBtn.Visible ? readyBtn : backBtn).SetFocus();
            else createBtn.SetFocus();
        }

        backBtn.Accepting += (_, e) =>
        {
            if (step == 2) { onLeaveRoom?.Invoke(); SetStep(0); }
            else if (step == 1) SetStep(0);
            else dialog.RequestStop();
            e.Handled = true;
        };
        createBtn.Accepting += (_, e) =>
        {
            if (step == 0)
            {
                SetStep(1);
            }
            else if (step == 1)
            {
                var name = roomNameInput.Text?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(name)) name = $"{playerName}'s Room";
                onSaveOnlineSettings?.Invoke(new OnlineRoomSettings(
                    RoomName: name,
                    MaxPlayers: maxPlayers,
                    BotCount: botCount,
                    MinRank: minRank,
                    AuctionOnDecline: auctionOnDecline,
                    DoubleGoOnLanding: doubleGoOnLanding,
                    FreeParkingPot: freeParkingPot,
                    BotPersonas: selectedBots.Take(botCount).Select(idx => BotPersonaRoster[idx].Name).ToArray()));
                awaitingTitleLbl.Text = $"Awaiting players in {name}...";
                awaitingDetails.RemoveAll();
                var detailBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
                var detailRow = 0;
                var activeRules = new List<string>();
                if (auctionOnDecline) activeRules.Add("Auction on decline");
                if (doubleGoOnLanding) activeRules.Add("Double GO on landing (£400)");
                if (freeParkingPot) activeRules.Add("Free Parking pot");
                var rulesText = activeRules.Count > 0 ? string.Join(" · ", activeRules) : "Standard rules";
                awaitingDetails.Add(new Label { X = 0, Y = detailRow++, Width = Dim.Fill(), Height = 1, Text = $"Rules: {rulesText}" });
                detailRow++;
                var seatsHeader = new Label { X = 0, Y = detailRow++, Width = Dim.Fill(), Height = 1, Text = "Players:" };
                seatsHeader.SetScheme(headerScheme);
                awaitingDetails.Add(seatsHeader);
                void AddReadyRow(string text, bool ready)
                {
                    if (ready)
                    {
                        var tick = new Label { X = 0, Y = detailRow, Width = 2, Height = 1, Text = "✓ " };
                        tick.SetScheme(new Terminal.Gui.Drawing.Scheme(
                            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.BrightGreen, detailBg)));
                        awaitingDetails.Add(tick);
                    }
                    awaitingDetails.Add(new Label { X = 2, Y = detailRow++, Width = Dim.Fill(), Height = 1, Text = text });
                }
                AddReadyRow(playerName, ready: true);
                for (var bi = 0; bi < botCount; bi++)
                    AddReadyRow(BotPersonaRoster[selectedBots[bi]].Name, ready: true);
                var openSlots = Math.Max(0, maxPlayers - 1 - botCount);
                for (var oi = 0; oi < openSlots; oi++)
                {
                    var availLbl = new Label { X = 2, Y = detailRow++, Width = Dim.Fill(), Height = 1, Text = "Available" };
                    availLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                        new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Gold, detailBg)));
                    awaitingDetails.Add(availLbl);
                }
                awaitingDetails.SetNeedsLayout();
                awaitingDetails.SetNeedsDraw();
                awaitingCountdownLbl.Y = 3 + detailRow + 1;
                awaitingCountdownLbl.Text = "Waiting for remaining players to join...";
                awaitingCountdownLbl.SetNeedsLayout();
                awaitingCountdownLbl.SetNeedsDraw();
                onCreateRoom(name, maxPlayers, botCount, minRank);
                isHost = true;
                SetStep(2);
            }
            e.Handled = true;
        };
        joinBtn.Accepting += (_, e) =>
        {
            var idx = roomsList.SelectedItem ?? -1;
            if (idx >= 0 && idx < roomIds.Count)
                onJoinRoom(roomIds[idx]);
            e.Handled = true;
        };

        dialog.AddButton(backBtn);
        dialog.AddButton(createBtn);
        dialog.AddButton(joinBtn);
        dialog.AddButton(readyBtn);

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                if (step == 2) { onLeaveRoom?.Invoke(); SetStep(0); }
                else if (step > 0) SetStep(0);
                else dialog.RequestStop();
                e.Handled = true;
            }
        };

        showRoom = (roomName, max, seats, startDeadline) =>
        {
            awaitingTitleLbl.Text = $"Awaiting players in {roomName}...";
            awaitingDetails.RemoveAll();
            var detailBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
            var detailRow = 0;
            var seatsHeader = new Label { X = 0, Y = detailRow++, Width = 26, Height = 1, Text = "Players:" };
            seatsHeader.SetScheme(headerScheme);
            awaitingDetails.Add(seatsHeader);
            var rulesHeader = new Label { X = 28, Y = 0, Width = Dim.Fill(), Height = 1, Text = "House rules:" };
            rulesHeader.SetScheme(headerScheme);
            awaitingDetails.Add(rulesHeader);
            awaitingDetails.Add(new Label { X = 28, Y = 1, Width = Dim.Fill(), Height = 1, Text = FormatRuleToggle(auctionOnDecline, "Auction on decline") });
            awaitingDetails.Add(new Label { X = 28, Y = 2, Width = Dim.Fill(), Height = 1, Text = FormatRuleToggle(doubleGoOnLanding, "Double GO (£400)") });
            awaitingDetails.Add(new Label { X = 28, Y = 3, Width = Dim.Fill(), Height = 1, Text = FormatRuleToggle(freeParkingPot, "Free Parking pot") });
            foreach (var (seatName, isReady) in seats)
            {
                if (isReady)
                {
                    var tick = new Label { X = 0, Y = detailRow, Width = 2, Height = 1, Text = "✓ " };
                    tick.SetScheme(new Terminal.Gui.Drawing.Scheme(
                        new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.BrightGreen, detailBg)));
                    awaitingDetails.Add(tick);
                }
                awaitingDetails.Add(new Label { X = 2, Y = detailRow++, Width = 24, Height = 1, Text = seatName });
            }
            var openSlots = Math.Max(0, max - seats.Count);
            for (var oi = 0; oi < openSlots; oi++)
            {
                var availLbl = new Label { X = 2, Y = detailRow++, Width = Dim.Fill(), Height = 1, Text = "Available" };
                availLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Gold, detailBg)));
                awaitingDetails.Add(availLbl);
            }
            awaitingDetails.SetNeedsLayout();
            awaitingDetails.SetNeedsDraw();
            awaitingCountdownLbl.Y = 3 + detailRow + 1;
            if (startDeadline is { } deadline)
            {
                var secs = Math.Max(0, (int)Math.Ceiling((deadline - DateTimeOffset.UtcNow).TotalSeconds));
                awaitingCountdownLbl.Text = $"Starting in {secs}s...";
            }
            else
            {
                awaitingCountdownLbl.Text = "Waiting for remaining players to join...";
            }
            awaitingCountdownLbl.SetNeedsLayout();
            awaitingCountdownLbl.SetNeedsDraw();
            SetStep(2);
        };

        createBtn.SetFocus();
        return dialog;
    }
}
