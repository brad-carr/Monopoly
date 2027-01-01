using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;
using Monopoly.Core.Players;
using Monopoly.Tui;
using Terminal.Gui.App;

var scenarioIdx = Array.IndexOf(args, "--scenario");
if (scenarioIdx >= 0)
{
    var scenarioName = scenarioIdx + 1 < args.Length ? args[scenarioIdx + 1] : null;
    if (string.IsNullOrWhiteSpace(scenarioName) || scenarioName.StartsWith('-'))
    {
        Console.Error.WriteLine($"Error: --scenario requires a scenario name. Available: {string.Join(", ", TuiScenarios.AllNames)}");
        return 1;
    }

    var scenario = TuiScenarios.TryCreate(scenarioName);
    if (scenario is null)
    {
        Console.Error.WriteLine($"Error: Unknown scenario '{scenarioName}'. Available: {string.Join(", ", TuiScenarios.AllNames)}");
        return 1;
    }

    using var scenarioUiApp = Application.Create().Init();
    var scenarioApp = new MonopolyTuiApp();
    var persona = new HumanTuiPersona(scenarioUiApp, "Brad", "🎩", scenarioApp);
    scenarioApp.UpdateState(scenario.View, scenario.EventLine, scenario.Dice);

    _ = Task.Run(async () =>
    {
        await Task.Delay(50);
        if (scenarioName.Equals("auction", StringComparison.OrdinalIgnoreCase))
        {
            var aliceId = scenario.View.Players.First(p => p.Name == "Alice").Id;
            int[] aliceBids = [280, 340, 410];
            foreach (var highBid in aliceBids)
            {
                var suggested = highBid + 30;
                IReadOnlyList<GameAction> roundActions =
                [
                    new GameAction.PlaceBid(39, suggested, HighBid: highBid, HighBidderId: aliceId),
                    new GameAction.PassAuction(39),
                ];
                var chosen = await persona.ChooseActionAsync(scenario.View, roundActions);
                if (chosen is GameAction.PassAuction)
                    break;
                await Task.Delay(600);
            }
            scenarioUiApp.Invoke(() => persona.CloseActiveAuction());
        }
        else if (scenarioName.Equals("propose-trade", StringComparison.OrdinalIgnoreCase))
        {
            while (true)
            {
                var chosen = await persona.ChooseActionAsync(scenario.View, scenario.Actions);
                if (chosen is not GameAction.ProposeTrade trade)
                    break;

                var offerVal = trade.OfferedPositions.Sum(p => scenario.View.Tiles[p].Price) + trade.OfferedCash;
                var reqVal = trade.RequestedPositions.Sum(p => scenario.View.Tiles[p].Price) + trade.RequestedCash;
                var gainToOpponent = offerVal - reqVal;
                if (gainToOpponent >= 50)
                    break;

                var targetName = scenario.View.Players.FirstOrDefault(p => p.Id == trade.TargetPlayerId)?.Name ?? "Opponent";
                persona.NotifyTradeRejected(trade, targetName);
            }
        }
        else if (scenarioName.Equals("dice", StringComparison.OrdinalIgnoreCase))
        {
            while (true)
            {
                var rollTcs = new TaskCompletionSource<bool>();
                scenarioUiApp.Invoke(() =>
                    scenarioApp.ShowActionBar("Dice Demo",
                        [(Terminal.Gui.Drivers.KeyCode.R, "R", "Roll Dice", () => rollTcs.TrySetResult(true)),
                         (Terminal.Gui.Drivers.KeyCode.Enter, "Enter", "Roll Again", () => rollTcs.TrySetResult(true))],
                        () => rollTcs.TrySetResult(false)));
                if (!await rollTcs.Task)
                    break;

                var d1 = Random.Shared.Next(1, 7);
                var d2 = Random.Shared.Next(1, 7);
                await TuiGameRenderer.AnimateDiceRollAsync(scenarioUiApp, scenarioApp, scenario.View, d1, d2, "Brad");
                var msg = d1 == d2 ? $"Brad rolled {d1}+{d2} (double!)" : $"Brad rolled {d1}+{d2}";
                scenarioUiApp.Invoke(() => scenarioApp.UpdateState(scenario.View, msg, (d1, d2, d1 == d2, "Brad")));
            }
        }
        else
        {
            await persona.ChooseActionAsync(scenario.View, scenario.Actions);
        }
        scenarioUiApp.Invoke(() => scenarioUiApp.RequestStop());
    });

    scenarioUiApp.Run(scenarioApp);
    return 0;
}

using var uiApp = Application.Create().Init();
var app = new MonopolyTuiApp();

var auctionOnDecline = false;
var doubleGoOnLanding = false;
var freeParkingPot = true;
var renderDelayMs = 150;
int? configuredHumans = null;
int? configuredBots = null;
string[]? configuredNames = null;
string[]? configuredBotPersonas = null;
var configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "monopoly", "config.toml");
string? configuredTheme = null;
string? configuredAlignment = null;
string? configuredEdition = null;
string? onlineRoomName = null;
int onlineMaxPlayers = 4;
int onlineBotCount = 1;
int onlineMinRank = 0;
bool? onlineAuctionOnDecline = null;
bool? onlineDoubleGoOnLanding = null;
bool? onlineFreeParkingPot = null;
string[]? onlineBotPersonas = null;
var hasOnlineSection = false;
if (File.Exists(configPath))
{
    var section = "";
    foreach (var raw in File.ReadAllLines(configPath))
    {
        var line = raw.Trim();
        if (line.Length == 0 || line.StartsWith('#'))
            continue;
        if (line.StartsWith('[') && line.EndsWith(']'))
        {
            section = line[1..^1].Trim().ToLowerInvariant();
            if (section == "online") hasOnlineSection = true;
            continue;
        }
        var eq = line.IndexOf('=');
        if (eq <= 0)
            continue;
        var key = line[..eq].Trim();
        var val = line[(eq + 1)..].Trim().Trim('"');
        if (section == "online")
        {
            switch (key)
            {
                case "room_name" when !string.IsNullOrWhiteSpace(val): onlineRoomName = val; break;
                case "max_players" when int.TryParse(val, out var mp) && mp is >= 2 and <= 5: onlineMaxPlayers = mp; break;
                case "bot_count" when int.TryParse(val, out var bc) && bc is >= 0 and <= 4: onlineBotCount = bc; break;
                case "min_rank" when int.TryParse(val, out var mr) && mr >= 0: onlineMinRank = mr; break;
                case "auction_on_decline" when bool.TryParse(val, out var b): onlineAuctionOnDecline = b; break;
                case "double_go_on_landing" when bool.TryParse(val, out var b): onlineDoubleGoOnLanding = b; break;
                case "free_parking_pot" when bool.TryParse(val, out var b): onlineFreeParkingPot = b; break;
                case "bot_personas" when !string.IsNullOrWhiteSpace(val):
                    onlineBotPersonas = val.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    break;
            }
            continue;
        }
        switch (key)
        {
            case "auction_on_decline" when bool.TryParse(val, out var b): auctionOnDecline = b; break;
            case "double_go_on_landing" when bool.TryParse(val, out var b): doubleGoOnLanding = b; break;
            case "free_parking_pot" when bool.TryParse(val, out var b): freeParkingPot = b; break;
            case "render_delay_ms" when int.TryParse(val, out var ms) && ms >= 0: renderDelayMs = ms; break;
            case "human_players" when int.TryParse(val, out var hp) && hp is >= 0 and <= 1: configuredHumans = hp; break;
            case "bot_players" when int.TryParse(val, out var bp) && bp is >= 0 and <= 5: configuredBots = bp; break;
            case "human_player_name" when !string.IsNullOrWhiteSpace(val):
                configuredNames = [val];
                break;
            case "bot_personas" when !string.IsNullOrWhiteSpace(val):
                configuredBotPersonas = val.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                break;
            case "theme" when !string.IsNullOrWhiteSpace(val):
                configuredTheme = val;
                app.ApplyTheme(val);
                break;
            case "alignment" when !string.IsNullOrWhiteSpace(val):
                configuredAlignment = val;
                app.ApplyAlignment(val);
                break;
            case "edition" when !string.IsNullOrWhiteSpace(val):
                configuredEdition = val;
                break;
        }
    }
}

var humanPersona = new HumanTuiPersona(uiApp, "Brad", "🎩", app);
var renderer = new TuiGameRenderer(
    uiApp,
    app,
    TimeSpan.FromMilliseconds(renderDelayMs),
    onTradeRejected: (rejected, v) =>
    {
        var myId = v.Players.FirstOrDefault(p => p.Name == "Brad")?.Id;
        if (myId is not null && rejected.FromPlayerId == myId)
        {
            var targetName = v.Players.FirstOrDefault(p => p.Id == rejected.ToPlayerId)?.Name ?? "Opponent";
            humanPersona.NotifyTradeRejected(
                new GameAction.ProposeTrade(
                    rejected.ToPlayerId,
                    rejected.OfferedCash,
                    rejected.RequestedCash,
                    rejected.OfferedPositions ?? [],
                    rejected.RequestedPositions ?? []),
                targetName);
        }
    },
    doubleGoOnLanding: doubleGoOnLanding);

Func<string, string, IPlayerPersona>[] botFactories =
[
    (n, t) => new SmartBot(n, t, new SmartBotWeights { RiskAppetite = 0.45, TradeCashFlexibility = 1.20 }),
    (n, t) => new SmartBot(n, t),
    (n, t) => new AlwaysBuyBot(n, t),
    (n, t) => new CautiousBot(n, t),
];
Random.Shared.Shuffle(botFactories);

IPlayerPersona[] personas =
[
    humanPersona,
    botFactories[0]("Alice", "🚗"),
    botFactories[1]("Charlie", "🐕"),
    botFactories[2]("Diana", "🚢"),
];

var defaultHumans = configuredHumans ?? (configuredNames is { Length: > 0 } ? configuredNames.Length : 1);
var defaultBots = configuredBots ?? Math.Max(0, 4 - defaultHumans);
var currentSettings = new TuiDialogs.GameSettings(
    HumanPlayers: defaultHumans,
    BotPlayers: defaultBots,
    AuctionOnDecline: auctionOnDecline,
    DoubleGoOnLanding: doubleGoOnLanding,
    FreeParkingPot: freeParkingPot,
    Theme: configuredTheme,
    Alignment: configuredAlignment,
    RenderDelayMs: renderDelayMs,
    HumanNames: configuredNames,
    BotPersonas: configuredBotPersonas,
    OnlineRoom: hasOnlineSection
        ? new TuiDialogs.OnlineRoomSettings(
            RoomName: onlineRoomName,
            MaxPlayers: onlineMaxPlayers,
            BotCount: onlineBotCount,
            MinRank: onlineMinRank,
            AuctionOnDecline: onlineAuctionOnDecline,
            DoubleGoOnLanding: onlineDoubleGoOnLanding,
            FreeParkingPot: onlineFreeParkingPot,
            BotPersonas: onlineBotPersonas)
        : null,
    Edition: configuredEdition ?? EditionLoader.DetectDefaultEdition());

using var cts = new CancellationTokenSource();
var returnToLobby = false;

_ = Task.Run(async () =>
{
    try
    {
        while (!cts.Token.IsCancellationRequested)
        {
            var loadedEdition = EditionLoader.Load(currentSettings.Edition);
            BoardView.ActiveEditionName = loadedEdition.Name;
            BoardView.ActiveCurrencySymbol = loadedEdition.CurrencySymbol;
            var currentBoard = loadedEdition.Board;
            var initialProps = currentBoard.Tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
            var previewView = new GameView(0, AccountId.Bank, currentBoard.Tiles, [], initialProps, 32, 12);
            uiApp.Invoke(() => app.UpdateState(previewView, null, null));
            Terminal.Gui.Views.Dialog? currentMenuDlg = null;
            Task? activeOnlineGame = null;
            TaskCompletionSource? onlineGameTcs = null;
            (int Die1, int Die2, bool IsDouble, string PlayerName)? lastOnlineDice = null;
            GameView? lastOnlineView = null;

            void SaveConfig(TuiDialogs.GameSettings saved)
            {
                currentSettings = saved;
                Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
                File.WriteAllLines(configPath,
                [
                    "# Monopoly — User Configuration",
                    $"edition = \"{saved.Edition}\"",
                    $"human_player_name = \"{saved.HumanNames?.FirstOrDefault() ?? Environment.UserName}\"",
                    $"render_delay_ms = {saved.RenderDelayMs}",
                    $"theme = \"{saved.Theme ?? MonopolyTheme.Current.Name}\"",
                    $"alignment = \"{saved.Alignment ?? "Top Left"}\"",
                    "",
                    "[offline]",
                    $"human_players = {saved.HumanPlayers}",
                    $"bot_players = {saved.BotPlayers}",
                    $"bot_personas = \"{string.Join(", ", saved.BotPersonas ?? [])}\"",
                    $"free_parking_pot = {saved.FreeParkingPot.ToString().ToLowerInvariant()}",
                    $"auction_on_decline = {saved.AuctionOnDecline.ToString().ToLowerInvariant()}",
                    $"double_go_on_landing = {saved.DoubleGoOnLanding.ToString().ToLowerInvariant()}",
                    .. (saved.OnlineRoom is { } o
                        ? new[]
                        {
                            "",
                            "[online]",
                            $"room_name = \"{o.RoomName ?? ""}\"",
                            $"max_players = {o.MaxPlayers}",
                            $"bot_count = {o.BotCount}",
                            $"min_rank = {o.MinRank}",
                            $"auction_on_decline = {(o.AuctionOnDecline ?? saved.AuctionOnDecline).ToString().ToLowerInvariant()}",
                            $"double_go_on_landing = {(o.DoubleGoOnLanding ?? saved.DoubleGoOnLanding).ToString().ToLowerInvariant()}",
                            $"free_parking_pot = {(o.FreeParkingPot ?? saved.FreeParkingPot).ToString().ToLowerInvariant()}",
                            $"bot_personas = \"{string.Join(", ", o.BotPersonas ?? [])}\"",
                        }
                        : Array.Empty<string>()),
                    $"alignment = \"{saved.Alignment ?? "Top Left"}\"",
                ]);
            }

            void ShowSettings()
            {
                var savedEdition = currentSettings.Edition;
                var saved = false;
                var dlg = TuiDialogs.CreateNewGameDialog(
                    currentSettings,
                    updated => { saved = true; SaveConfig(updated); },
                    app.GetScheme(),
                    app.StatsTableBottomY,
                    onSave: updated => { saved = true; SaveConfig(updated); },
                    onThemeChanged: name => app.ApplyTheme(name),
                    onAlignmentChanged: name => app.ApplyAlignment(name),
                    onEditionChanged: code =>
                    {
                        var ed = EditionLoader.Load(code);
                        BoardView.ActiveEditionName = ed.Name;
                        BoardView.ActiveCurrencySymbol = ed.CurrencySymbol;
                        var props = ed.Board.Tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
                        previewView = new GameView(0, AccountId.Bank, ed.Board.Tiles, [], props, 32, 12);
                        app.UpdateState(previewView, null, null);
                    },
                    isSettingsOnly: true);
                dlg.Title = " Settings ";
                try { uiApp.Run(dlg); }
                finally
                {
                    dlg.Dispose();
                    if (!saved && !string.Equals(BoardView.ActiveEditionName, EditionLoader.Load(savedEdition).Name, StringComparison.Ordinal))
                    {
                        var ed = EditionLoader.Load(savedEdition);
                        BoardView.ActiveEditionName = ed.Name;
                        BoardView.ActiveCurrencySymbol = ed.CurrencySymbol;
                        var props = ed.Board.Tiles.Select(t => new PropertySnapshot(t.Position, null, 0, false)).ToList();
                        previewView = new GameView(0, AccountId.Bank, ed.Board.Tiles, [], props, 32, 12);
                        app.UpdateState(previewView, null, null);
                    }
                }
            }

            var isOnlineConnected = false;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(400) };
                using var resp = await http.GetAsync("http://localhost:5000/health", cts.Token);
                isOnlineConnected = resp.IsSuccessStatusCode;
            }
            catch
            {
                isOnlineConnected = false;
            }

            Action<bool>? setOnlineStatus = null;
            void ShowLobby()
            {
                var playerName = currentSettings.HumanNames?.FirstOrDefault() ?? Environment.UserName;
                var wsClient = new Monopoly.Client.MonopolyWebSocketClient();
                using var lobbyCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
                Action<IReadOnlyList<string>, IReadOnlyList<(string RoomId, string Summary)>>? updateLobby = null;
                Action<string>? appendChat = null;
                Action<string, bool>? appendChatWithOwner = null;
                Action<string, int, IReadOnlyList<(string Name, bool IsReady)>, DateTimeOffset?>? showRoom = null;
                Terminal.Gui.Views.Dialog? activeDlg = null;
                string? currentRoomId = null;

                var users = new List<string>();
                var rooms = new Dictionary<string, (string RoomId, string Summary)>();
                string? myUserId = null;

                void PushLobby() => uiApp.Invoke(() => updateLobby?.Invoke(users.ToList(), rooms.Values.ToList()));

                _ = Task.Run(async () =>
                {
                    try
                    {
                        await wsClient.ConnectAsync(new Uri("ws://localhost:5000/ws/lobby"), lobbyCts.Token);
                        await wsClient.IdentifyAsync(playerName, ct: lobbyCts.Token);

                        await foreach (var doc in wsClient.ReceiveAsync(lobbyCts.Token))
                        {
                            using (doc)
                            {
                                var root = doc.RootElement;
                                if (!root.TryGetProperty("type", out var tp)) continue;
                                var t = tp.GetString();
                                if (t == "welcome" && root.TryGetProperty("userId", out var uidProp))
                                {
                                    myUserId = uidProp.GetString();
                                }
                                else if (t is "lobby_snapshot" or "presence_updated" && root.TryGetProperty("onlineUsers", out var ou))
                                {
                                    users.Clear();
                                    var parsed = new List<(string? Id, string Name)>();
                                    foreach (var u in ou.EnumerateArray())
                                    {
                                        if (u.TryGetProperty("DisplayName", out var dn) || u.TryGetProperty("displayName", out dn))
                                        {
                                            var name = dn.GetString() ?? "Player";
                                            var uid = u.TryGetProperty("UserId", out var up) || u.TryGetProperty("userId", out up) ? up.GetString() : null;
                                            parsed.Add((uid, name));
                                        }
                                    }
                                    users.AddRange(TuiDialogs.FormatOnlineUsers(parsed, myUserId));
                                    if (t == "lobby_snapshot" && root.TryGetProperty("rooms", out var rs))
                                    {
                                        rooms.Clear();
                                        foreach (var r in rs.EnumerateArray())
                                        {
                                            var rid = r.GetProperty("RoomId").GetString() ?? "";
                                            var rname = r.GetProperty("Name").GetString() ?? "Room";
                                            var seats = r.GetProperty("Seats").GetArrayLength();
                                            var max = r.GetProperty("MaxPlayers").GetInt32();
                                            rooms[rid] = (rid, $"{rname} ({seats}/{max})");
                                        }
                                    }
                                    PushLobby();
                                }
                                else if (t == "room_updated" && root.TryGetProperty("room", out var r))
                                {
                                    var rid = r.GetProperty("RoomId").GetString() ?? "";
                                    var rname = r.GetProperty("Name").GetString() ?? "Room";
                                    var seatsEl = r.GetProperty("Seats");
                                    var seats = seatsEl.GetArrayLength();
                                    var max = r.GetProperty("MaxPlayers").GetInt32();
                                    rooms[rid] = (rid, $"{rname} ({seats}/{max})");
                                    PushLobby();
                                    var readyCount = 0;
                                    var seatUsers = new List<(string? Id, string Name)>();
                                    var seatReady = new List<bool>();
                                    var iAmInRoom = false;
                                    foreach (var seat in seatsEl.EnumerateArray())
                                    {
                                        var seatId = seat.TryGetProperty("UserId", out var uid) ? uid.GetString() : null;
                                        var seatName = seat.TryGetProperty("DisplayName", out var dn) ? dn.GetString() ?? "?" : "?";
                                        var isBot = seat.TryGetProperty("IsBot", out var ib) && ib.GetBoolean();
                                        if (isBot) seatName = $"{seatName} 🤖";
                                        var isReady = seat.TryGetProperty("IsReady", out var rdy) && rdy.GetBoolean();
                                        if (isReady) readyCount++;
                                        seatUsers.Add((seatId, seatName));
                                        seatReady.Add(isReady);
                                        if (myUserId is not null && seatId == myUserId)
                                            iAmInRoom = true;
                                    }
                                    rooms[rid] = (rid, $"{rname} ({seats}/{max}, {readyCount} ready)");
                                    PushLobby();
                                    var seatNames = TuiDialogs.FormatOnlineUsers(seatUsers, myUserId);
                                    var seatEntries = seatNames.Select((n, idx) => (n, seatReady[idx])).ToList();
                                    DateTimeOffset? startDeadline = null;
                                    if (r.TryGetProperty("StartDeadline", out var sd) && sd.ValueKind == System.Text.Json.JsonValueKind.String && DateTimeOffset.TryParse(sd.GetString(), out var parsedSd))
                                        startDeadline = parsedSd;
                                    if (iAmInRoom)
                                    {
                                        currentRoomId = rid;
                                        uiApp.Invoke(() => showRoom?.Invoke(rname, max, seatEntries, startDeadline));
                                    }
                                }
                                else if (t == "room_removed" && root.TryGetProperty("roomId", out var rem))
                                {
                                    rooms.Remove(rem.GetString() ?? "");
                                    PushLobby();
                                }
                                else if (t == "game_started")
                                {
                                    var rname = root.TryGetProperty("roomName", out var rn) ? rn.GetString() ?? "Room" : "Room";
                                    uiApp.Invoke(() =>
                                    {
                                        if (appendChatWithOwner is not null)
                                            appendChatWithOwner($"* Room '{rname}' started", false);
                                        else
                                            appendChat?.Invoke($"* Room '{rname}' started");
                                    });
                                }
                                else if (t == "initialise_game")
                                {
                                    var initRoster = new List<(string? UserId, string Name, string Token, bool IsBot)>();
                                    if (root.TryGetProperty("roster", out var rEl))
                                    {
                                        foreach (var s in rEl.EnumerateArray())
                                        {
                                            initRoster.Add((
                                                s.TryGetProperty("userId", out var uid) ? uid.GetString() : null,
                                                s.TryGetProperty("displayName", out var dn) ? dn.GetString() ?? "Player" : "Player",
                                                s.TryGetProperty("token", out var tk) ? tk.GetString() ?? "🎩" : "🎩",
                                                s.TryGetProperty("isBot", out var ib) && ib.GetBoolean()));
                                        }
                                    }
                                    var initRules = new GameRules();
                                    if (root.TryGetProperty("houseRules", out var hr))
                                    {
                                        initRules = new GameRules(
                                            AuctionOnDecline: hr.TryGetProperty("auctionOnDecline", out var aod) && aod.GetBoolean(),
                                            DoubleGoOnLanding: hr.TryGetProperty("doubleGoOnLanding", out var dgol) && dgol.GetBoolean(),
                                            FreeParkingPot: !hr.TryGetProperty("freeParkingPot", out var fpp) || fpp.GetBoolean());
                                    }
                                    uiApp.Invoke(() =>
                                    {
                                        if (activeDlg is not null)
                                        {
                                            activeDlg.Visible = false;
                                            activeDlg.RequestStop();
                                        }
                                        if (currentMenuDlg is not null)
                                        {
                                            currentMenuDlg.Visible = false;
                                            currentMenuDlg.RequestStop();
                                        }
                                        app.SetDimmed(false);
                                        onlineGameTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                                        activeOnlineGame = onlineGameTcs.Task;
                                        app.OnLeaveGame = () => onlineGameTcs?.TrySetResult();
                                        lastOnlineDice = null;
                                        var initEdition = EditionLoader.Load(currentSettings.Edition);
                                        BoardView.ActiveEditionName = initEdition.Name;
                                        BoardView.ActiveCurrencySymbol = initEdition.CurrencySymbol;
                                        var initProps = initEdition.Board.Tiles.Select(tl => new PropertySnapshot(tl.Position, null, 0, false)).ToList();
                                        var initView = new GameView(0, AccountId.Bank, initEdition.Board.Tiles, [], initProps, 32, 12);
                                        app.UpdateState(initView, "Starting online game...", null);
                                    });
                                }
                                else if (t == "game_event")
                                {
                                    var turnNumber = root.TryGetProperty("turnNumber", out var tn) ? tn.GetInt32() : 0;
                                    var freeParkingPot = root.TryGetProperty("freeParkingPot", out var fp) ? fp.GetInt32() : 0;
                                    var summary = root.TryGetProperty("summary", out var sm) ? sm.GetString() : null;
                                    var currentIdStr = root.TryGetProperty("currentPlayerId", out var cid) ? cid.GetString() : null;
                                    var currentPlayerId = Guid.TryParse(currentIdStr, out var cGuid) ? new AccountId(cGuid) : AccountId.Bank;
                                    var eventType = root.TryGetProperty("eventType", out var et) ? et.GetString() : null;
                                    if (eventType == "TurnStarted")
                                        lastOnlineDice = null;
                                    if (root.TryGetProperty("dice", out var diceEl) && diceEl.ValueKind == System.Text.Json.JsonValueKind.Object)
                                    {
                                        lastOnlineDice = (
                                            diceEl.GetProperty("die1").GetInt32(),
                                            diceEl.GetProperty("die2").GetInt32(),
                                            diceEl.GetProperty("isDouble").GetBoolean(),
                                            diceEl.GetProperty("playerName").GetString() ?? "?");
                                    }
                                    var onlinePlayers = new List<AccountSnapshot>();
                                    if (root.TryGetProperty("players", out var pls) && pls.ValueKind == System.Text.Json.JsonValueKind.Array)
                                    {
                                        foreach (var pEl in pls.EnumerateArray())
                                        {
                                            var pid = Guid.TryParse(pEl.GetProperty("id").GetString(), out var pGuid) ? new AccountId(pGuid) : new AccountId(Guid.NewGuid());
                                            var pType = Enum.TryParse<AccountType>(pEl.GetProperty("type").GetString(), out var pt) ? pt : AccountType.Player;
                                            var isBot = pEl.TryGetProperty("isBot", out var ib) && ib.GetBoolean();
                                            var pName = pEl.GetProperty("name").GetString() ?? "?";
                                            if (isBot) pName = $"{pName} 🤖";
                                            onlinePlayers.Add(new AccountSnapshot(
                                                pid,
                                                pName,
                                                pEl.GetProperty("token").GetString() ?? "",
                                                pEl.GetProperty("cash").GetInt32(),
                                                pEl.GetProperty("position").GetInt32(),
                                                pEl.GetProperty("inJail").GetBoolean(),
                                                pEl.GetProperty("jailTurns").GetInt32(),
                                                0,
                                                pEl.GetProperty("isBankrupt").GetBoolean(),
                                                [],
                                                Type: pType));
                                        }
                                    }
                                    var onlineProps = new List<PropertySnapshot>();
                                    if (root.TryGetProperty("properties", out var prEl) && prEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                                    {
                                        foreach (var propEl in prEl.EnumerateArray())
                                        {
                                            var ownerStr = propEl.TryGetProperty("ownerId", out var oEl) && oEl.ValueKind == System.Text.Json.JsonValueKind.String ? oEl.GetString() : null;
                                            AccountId? ownerId = Guid.TryParse(ownerStr, out var oGuid) ? new AccountId(oGuid) : null;
                                            onlineProps.Add(new PropertySnapshot(
                                                propEl.GetProperty("position").GetInt32(),
                                                ownerId,
                                                propEl.GetProperty("houses").GetInt32(),
                                                propEl.GetProperty("isMortgaged").GetBoolean()));
                                        }
                                    }
                                    var diceToShow = lastOnlineDice;
                                    uiApp.Invoke(() =>
                                    {
                                        var ed = EditionLoader.Load(currentSettings.Edition);
                                        var props = onlineProps.Count > 0
                                            ? onlineProps
                                            : ed.Board.Tiles.Select(tl => new PropertySnapshot(tl.Position, null, 0, false)).ToList();
                                        var playersWithOwned = onlinePlayers.Select(p =>
                                            p with { OwnedPositions = props.Where(pr => pr.OwnerId == p.Id).Select(pr => pr.Position).ToList() }).ToList();
                                        var view = new GameView(turnNumber, currentPlayerId, ed.Board.Tiles, playersWithOwned, props, 32, 12);
                                        lastOnlineView = view;
                                        app.UpdateState(view, summary, diceToShow);
                                    });
                                }
                                else if (t == "game_ended")
                                {
                                    onlineGameTcs?.TrySetResult();
                                }
                                else if (t == "player_action_required")
                                {
                                    var actionRoomId = root.TryGetProperty("roomId", out var arid) ? arid.GetString() ?? "" : "";
                                    var requestId = root.TryGetProperty("requestId", out var reqId) ? reqId.GetString() ?? "" : "";
                                    var parsedActions = new List<GameAction>();
                                    if (root.TryGetProperty("validActions", out var vaEl) && vaEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                                    {
                                        foreach (var aEl in vaEl.EnumerateArray())
                                        {
                                            var kind = aEl.TryGetProperty("kind", out var k) ? k.GetString() ?? "EndTurn" : "EndTurn";
                                            var pos = aEl.TryGetProperty("position", out var pEl) && pEl.ValueKind == System.Text.Json.JsonValueKind.Number ? pEl.GetInt32() : (int?)null;
                                            var amt = aEl.TryGetProperty("amount", out var amEl) && amEl.ValueKind == System.Text.Json.JsonValueKind.Number ? amEl.GetInt32() : (int?)null;
                                            parsedActions.Add(OnlineActionFormatter.ParseAction(kind, pos, amt));
                                        }
                                    }
                                    if (parsedActions.Count > 0)
                                    {
                                        uiApp.Invoke(() =>
                                        {
                                            var viewForPrompt = lastOnlineView;
                                            if (viewForPrompt is null) return;
                                            if (activeDlg is not null)
                                            {
                                                activeDlg.Visible = false;
                                                activeDlg.RequestStop();
                                            }
                                            if (currentMenuDlg is not null)
                                            {
                                                currentMenuDlg.Visible = false;
                                                currentMenuDlg.RequestStop();
                                            }
                                            var chosenIdx = 0;
                                            var (title, prompt) = TuiDialogs.GetPromptForActions(viewForPrompt, parsedActions);
                                            var (dlg, _) = TuiDialogs.CreateActionDialog(
                                                title,
                                                prompt,
                                                viewForPrompt,
                                                parsedActions,
                                                action =>
                                                {
                                                    var idx = parsedActions.IndexOf(action);
                                                    chosenIdx = idx >= 0 ? idx : 0;
                                                },
                                                app.GetScheme(),
                                                app.StatsTableBottomY);
                                            try { uiApp.Run(dlg); }
                                            finally { dlg.Dispose(); }

                                            _ = Task.Run(async () =>
                                            {
                                                await wsClient.SendAsync(new
                                                {
                                                    type = "player_action_response",
                                                    roomId = actionRoomId,
                                                    requestId,
                                                    actionIndex = chosenIdx,
                                                }, CancellationToken.None);
                                            });
                                        });
                                    }
                                }
                                else if (t == "lobby_chat_message")
                                {
                                    var fromId = root.TryGetProperty("userId", out var fid) ? fid.GetString() : null;
                                    var from = root.GetProperty("from").GetString() ?? "?";
                                    var text = root.GetProperty("text").GetString() ?? "";
                                    var isOwn = myUserId is not null && fromId == myUserId;
                                    uiApp.Invoke(() =>
                                    {
                                        if (appendChatWithOwner is not null)
                                            appendChatWithOwner($"{from}: {text}", isOwn);
                                        else
                                            appendChat?.Invoke($"{from}: {text}");
                                    });
                                }
                            }
                        }
                        if (!lobbyCts.IsCancellationRequested)
                        {
                            isOnlineConnected = false;
                            uiApp.Invoke(() =>
                            {
                                setOnlineStatus?.Invoke(false);
                                activeDlg?.RequestStop();
                            });
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex)
                    {
                        uiApp.Invoke(() => appendChat?.Invoke($"[Error] {ex.Message}"));
                    }
                }, lobbyCts.Token);

                var dlg = TuiDialogs.CreateLobbyDialog(
                    playerName,
                    onSendChat: text => _ = wsClient.SendLobbyChatAsync(text, lobbyCts.Token),
                    onCreateRoom: (name, max, bots, minRank) => _ = wsClient.CreateRoomAsync(
                        name, max, bots, minRank,
                        auctionOnDecline: currentSettings.OnlineRoom?.AuctionOnDecline ?? currentSettings.AuctionOnDecline,
                        doubleGoOnLanding: currentSettings.OnlineRoom?.DoubleGoOnLanding ?? currentSettings.DoubleGoOnLanding,
                        freeParkingPot: currentSettings.OnlineRoom?.FreeParkingPot ?? currentSettings.FreeParkingPot,
                        ct: lobbyCts.Token),
                    onJoinRoom: rid => _ = wsClient.JoinRoomAsync(rid, ct: lobbyCts.Token),
                    out updateLobby,
                    out appendChat,
                    out showRoom,
                    app.GetScheme(),
                    app.StatsTableBottomY,
                    initialSettings: currentSettings,
                    onSaveOnlineSettings: online => SaveConfig(currentSettings with { OnlineRoom = online }),
                    onReady: () => { if (currentRoomId is not null) _ = wsClient.SendAsync(new { type = "set_ready", roomId = currentRoomId, ready = true }, lobbyCts.Token); },
                    onLeaveRoom: () => { if (currentRoomId is { } rid) { _ = wsClient.LeaveRoomAsync(rid, lobbyCts.Token); currentRoomId = null; } },
                    registerAppendChatWithOwner: cb => appendChatWithOwner = cb);
                activeDlg = dlg;
                try { uiApp.Run(dlg); }
                finally
                {
                    _ = Task.Run(async () =>
                    {
                        using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                        await wsClient.CloseAsync(closeCts.Token);
                        lobbyCts.Cancel();
                        await wsClient.DisposeAsync();
                    });
                    dlg.Dispose();
                }
            }

            var menuTcs = new TaskCompletionSource<TuiDialogs.MainMenuChoice>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var menuCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
            _ = Task.Run(async () =>
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(400) };
                while (!menuCts.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), menuCts.Token).ConfigureAwait(false);
                    bool online;
                    try
                    {
                        using var resp = await http.GetAsync("http://localhost:5000/health", menuCts.Token);
                        online = resp.IsSuccessStatusCode;
                    }
                    catch
                    {
                        online = false;
                    }
                    if (online != isOnlineConnected)
                    {
                        isOnlineConnected = online;
                        uiApp.Invoke(() => setOnlineStatus?.Invoke(online));
                    }
                }
            }, menuCts.Token);

            if (returnToLobby)
            {
                returnToLobby = false;
                menuCts.Cancel();
                menuTcs.TrySetResult(TuiDialogs.MainMenuChoice.EnterLobby);
            }
            else
            {
                uiApp.Invoke(() =>
                {
                    app.ResetState();
                    app.UpdateState(previewView, null, null);
                    app.SetDimmed(true);
                    var menuDlg = TuiDialogs.CreateMainMenuDialog(
                        isOnlineConnected: isOnlineConnected,
                        choice => menuTcs.TrySetResult(choice),
                        out setOnlineStatus,
                        app.GetScheme(),
                        app.StatsTableBottomY,
                        onSettings: ShowSettings,
                        onLobby: ShowLobby);
                    currentMenuDlg = menuDlg;
                    try
                    {
                        uiApp.Run(menuDlg);
                    }
                    finally
                    {
                        currentMenuDlg = null;
                        menuCts.Cancel();
                        menuDlg.Dispose();
                        app.SetDimmed(false);
                    }
                    if (activeOnlineGame is not null)
                        menuTcs.TrySetResult(TuiDialogs.MainMenuChoice.None);
                    else
                        menuTcs.TrySetResult(TuiDialogs.MainMenuChoice.Quit);
                });
            }

            var menuChoice = await menuTcs.Task;
            if (activeOnlineGame is not null)
            {
                await activeOnlineGame;
                app.OnLeaveGame = null;
                try
                {
                    using var healthHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(1) };
                    using var resp = await healthHttp.GetAsync("http://localhost:5000/health", cts.Token);
                    returnToLobby = resp.IsSuccessStatusCode;
                }
                catch
                {
                    returnToLobby = false;
                }
                continue;
            }
            if (returnToLobby)
            {
                returnToLobby = false;
                menuChoice = TuiDialogs.MainMenuChoice.EnterLobby;
            }
            if (menuChoice == TuiDialogs.MainMenuChoice.Quit || menuChoice == TuiDialogs.MainMenuChoice.None)
            {
                uiApp.Invoke(() => uiApp.RequestStop(app));
                break;
            }

            if (menuChoice == TuiDialogs.MainMenuChoice.EnterLobby)
            {
                var playerName = currentSettings.HumanNames?.FirstOrDefault() ?? Environment.UserName;
                await using var wsClient = new Monopoly.Client.MonopolyWebSocketClient();
                using var lobbyCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
                Action<IReadOnlyList<string>, IReadOnlyList<(string RoomId, string Summary)>>? updateLobby = null;
                Action<string>? appendChat = null;
                Action<string, bool>? appendChatWithOwner = null;
                Action<string, int, IReadOnlyList<(string Name, bool IsReady)>, DateTimeOffset?>? showRoom = null;
                Terminal.Gui.Views.Dialog? activeDlg = null;
                string? currentRoomId = null;

                var users = new List<string>();
                var rooms = new Dictionary<string, (string RoomId, string Summary)>();
                string? myUserId = null;

                void PushLobby() => uiApp.Invoke(() => updateLobby?.Invoke(users.ToList(), rooms.Values.ToList()));

                _ = Task.Run(async () =>
                {
                    try
                    {
                        await wsClient.ConnectAsync(new Uri("ws://localhost:5000/ws/lobby"), lobbyCts.Token);
                        await wsClient.IdentifyAsync(playerName, ct: lobbyCts.Token);

                        await foreach (var doc in wsClient.ReceiveAsync(lobbyCts.Token))
                        {
                            using (doc)
                            {
                                var root = doc.RootElement;
                                if (!root.TryGetProperty("type", out var tp)) continue;
                                var t = tp.GetString();
                                if (t == "welcome" && root.TryGetProperty("userId", out var uidProp))
                                {
                                    myUserId = uidProp.GetString();
                                }
                                else if (t is "lobby_snapshot" or "presence_updated" && root.TryGetProperty("onlineUsers", out var ou))
                                {
                                    users.Clear();
                                    var parsed = new List<(string? Id, string Name)>();
                                    foreach (var u in ou.EnumerateArray())
                                    {
                                        if (u.TryGetProperty("DisplayName", out var dn) || u.TryGetProperty("displayName", out dn))
                                        {
                                            var name = dn.GetString() ?? "Player";
                                            var uid = u.TryGetProperty("UserId", out var up) || u.TryGetProperty("userId", out up) ? up.GetString() : null;
                                            parsed.Add((uid, name));
                                        }
                                    }
                                    users.AddRange(TuiDialogs.FormatOnlineUsers(parsed, myUserId));
                                    if (t == "lobby_snapshot" && root.TryGetProperty("rooms", out var rs))
                                    {
                                        rooms.Clear();
                                        foreach (var r in rs.EnumerateArray())
                                        {
                                            var rid = r.GetProperty("RoomId").GetString() ?? "";
                                            var rname = r.GetProperty("Name").GetString() ?? "Room";
                                            var seats = r.GetProperty("Seats").GetArrayLength();
                                            var max = r.GetProperty("MaxPlayers").GetInt32();
                                            rooms[rid] = (rid, $"{rname} ({seats}/{max})");
                                        }
                                    }
                                    PushLobby();
                                }
                                else if (t == "room_updated" && root.TryGetProperty("room", out var r))
                                {
                                    var rid = r.GetProperty("RoomId").GetString() ?? "";
                                    var rname = r.GetProperty("Name").GetString() ?? "Room";
                                    var seatsEl = r.GetProperty("Seats");
                                    var seats = seatsEl.GetArrayLength();
                                    var max = r.GetProperty("MaxPlayers").GetInt32();
                                    rooms[rid] = (rid, $"{rname} ({seats}/{max})");
                                    PushLobby();
                                    var readyCount = 0;
                                    var seatUsers = new List<(string? Id, string Name)>();
                                    var seatReady = new List<bool>();
                                    var iAmInRoom = false;
                                    foreach (var seat in seatsEl.EnumerateArray())
                                    {
                                        var seatId = seat.TryGetProperty("UserId", out var uid) ? uid.GetString() : null;
                                        var seatName = seat.TryGetProperty("DisplayName", out var dn) ? dn.GetString() ?? "?" : "?";
                                        var isBot = seat.TryGetProperty("IsBot", out var ib) && ib.GetBoolean();
                                        if (isBot) seatName = $"{seatName} 🤖";
                                        var isReady = seat.TryGetProperty("IsReady", out var rdy) && rdy.GetBoolean();
                                        if (isReady) readyCount++;
                                        seatUsers.Add((seatId, seatName));
                                        seatReady.Add(isReady);
                                        if (myUserId is not null && seatId == myUserId)
                                            iAmInRoom = true;
                                    }
                                    rooms[rid] = (rid, $"{rname} ({seats}/{max}, {readyCount} ready)");
                                    PushLobby();
                                    var seatNames = TuiDialogs.FormatOnlineUsers(seatUsers, myUserId);
                                    var seatEntries = seatNames.Select((n, idx) => (n, seatReady[idx])).ToList();
                                    DateTimeOffset? startDeadline = null;
                                    if (r.TryGetProperty("StartDeadline", out var sd) && sd.ValueKind == System.Text.Json.JsonValueKind.String && DateTimeOffset.TryParse(sd.GetString(), out var parsedSd))
                                        startDeadline = parsedSd;
                                    if (iAmInRoom)
                                    {
                                        currentRoomId = rid;
                                        uiApp.Invoke(() => showRoom?.Invoke(rname, max, seatEntries, startDeadline));
                                    }
                                }
                                else if (t == "room_removed" && root.TryGetProperty("roomId", out var rem))
                                {
                                    rooms.Remove(rem.GetString() ?? "");
                                    PushLobby();
                                }
                                else if (t == "game_started")
                                {
                                    var rname = root.TryGetProperty("roomName", out var rn) ? rn.GetString() ?? "Room" : "Room";
                                    uiApp.Invoke(() =>
                                    {
                                        if (appendChatWithOwner is not null)
                                            appendChatWithOwner($"* Room '{rname}' started", false);
                                        else
                                            appendChat?.Invoke($"* Room '{rname}' started");
                                    });
                                }
                                else if (t == "initialise_game")
                                {
                                    var initRoster = new List<(string? UserId, string Name, string Token, bool IsBot)>();
                                    if (root.TryGetProperty("roster", out var rEl))
                                    {
                                        foreach (var s in rEl.EnumerateArray())
                                        {
                                            initRoster.Add((
                                                s.TryGetProperty("userId", out var uid) ? uid.GetString() : null,
                                                s.TryGetProperty("displayName", out var dn) ? dn.GetString() ?? "Player" : "Player",
                                                s.TryGetProperty("token", out var tk) ? tk.GetString() ?? "🎩" : "🎩",
                                                s.TryGetProperty("isBot", out var ib) && ib.GetBoolean()));
                                        }
                                    }
                                    var initRules = new GameRules();
                                    if (root.TryGetProperty("houseRules", out var hr))
                                    {
                                        initRules = new GameRules(
                                            AuctionOnDecline: hr.TryGetProperty("auctionOnDecline", out var aod) && aod.GetBoolean(),
                                            DoubleGoOnLanding: hr.TryGetProperty("doubleGoOnLanding", out var dgol) && dgol.GetBoolean(),
                                            FreeParkingPot: !hr.TryGetProperty("freeParkingPot", out var fpp) || fpp.GetBoolean());
                                    }
                                    uiApp.Invoke(() =>
                                    {
                                        if (activeDlg is not null)
                                        {
                                            activeDlg.Visible = false;
                                            activeDlg.RequestStop();
                                        }
                                        if (currentMenuDlg is not null)
                                        {
                                            currentMenuDlg.Visible = false;
                                            currentMenuDlg.RequestStop();
                                        }
                                        app.SetDimmed(false);
                                        onlineGameTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                                        activeOnlineGame = onlineGameTcs.Task;
                                        app.OnLeaveGame = () => onlineGameTcs?.TrySetResult();
                                        lastOnlineDice = null;
                                        var initEdition = EditionLoader.Load(currentSettings.Edition);
                                        BoardView.ActiveEditionName = initEdition.Name;
                                        BoardView.ActiveCurrencySymbol = initEdition.CurrencySymbol;
                                        var initProps = initEdition.Board.Tiles.Select(tl => new PropertySnapshot(tl.Position, null, 0, false)).ToList();
                                        var initView = new GameView(0, AccountId.Bank, initEdition.Board.Tiles, [], initProps, 32, 12);
                                        app.UpdateState(initView, "Starting online game...", null);
                                    });
                                }
                                else if (t == "game_event")
                                {
                                    var turnNumber = root.TryGetProperty("turnNumber", out var tn) ? tn.GetInt32() : 0;
                                    var freeParkingPot = root.TryGetProperty("freeParkingPot", out var fp) ? fp.GetInt32() : 0;
                                    var summary = root.TryGetProperty("summary", out var sm) ? sm.GetString() : null;
                                    var currentIdStr = root.TryGetProperty("currentPlayerId", out var cid) ? cid.GetString() : null;
                                    var currentPlayerId = Guid.TryParse(currentIdStr, out var cGuid) ? new AccountId(cGuid) : AccountId.Bank;
                                    var eventType = root.TryGetProperty("eventType", out var et) ? et.GetString() : null;
                                    if (eventType == "TurnStarted")
                                        lastOnlineDice = null;
                                    if (root.TryGetProperty("dice", out var diceEl) && diceEl.ValueKind == System.Text.Json.JsonValueKind.Object)
                                    {
                                        lastOnlineDice = (
                                            diceEl.GetProperty("die1").GetInt32(),
                                            diceEl.GetProperty("die2").GetInt32(),
                                            diceEl.GetProperty("isDouble").GetBoolean(),
                                            diceEl.GetProperty("playerName").GetString() ?? "?");
                                    }
                                    var onlinePlayers = new List<AccountSnapshot>();
                                    if (root.TryGetProperty("players", out var pls) && pls.ValueKind == System.Text.Json.JsonValueKind.Array)
                                    {
                                        foreach (var pEl in pls.EnumerateArray())
                                        {
                                            var pid = Guid.TryParse(pEl.GetProperty("id").GetString(), out var pGuid) ? new AccountId(pGuid) : new AccountId(Guid.NewGuid());
                                            var pType = Enum.TryParse<AccountType>(pEl.GetProperty("type").GetString(), out var pt) ? pt : AccountType.Player;
                                            var isBot = pEl.TryGetProperty("isBot", out var ib) && ib.GetBoolean();
                                            var pName = pEl.GetProperty("name").GetString() ?? "?";
                                            if (isBot) pName = $"{pName} 🤖";
                                            onlinePlayers.Add(new AccountSnapshot(
                                                pid,
                                                pName,
                                                pEl.GetProperty("token").GetString() ?? "",
                                                pEl.GetProperty("cash").GetInt32(),
                                                pEl.GetProperty("position").GetInt32(),
                                                pEl.GetProperty("inJail").GetBoolean(),
                                                pEl.GetProperty("jailTurns").GetInt32(),
                                                0,
                                                pEl.GetProperty("isBankrupt").GetBoolean(),
                                                [],
                                                Type: pType));
                                        }
                                    }
                                    var onlineProps = new List<PropertySnapshot>();
                                    if (root.TryGetProperty("properties", out var prEl) && prEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                                    {
                                        foreach (var propEl in prEl.EnumerateArray())
                                        {
                                            var ownerStr = propEl.TryGetProperty("ownerId", out var oEl) && oEl.ValueKind == System.Text.Json.JsonValueKind.String ? oEl.GetString() : null;
                                            AccountId? ownerId = Guid.TryParse(ownerStr, out var oGuid) ? new AccountId(oGuid) : null;
                                            onlineProps.Add(new PropertySnapshot(
                                                propEl.GetProperty("position").GetInt32(),
                                                ownerId,
                                                propEl.GetProperty("houses").GetInt32(),
                                                propEl.GetProperty("isMortgaged").GetBoolean()));
                                        }
                                    }
                                    var diceToShow = lastOnlineDice;
                                    uiApp.Invoke(() =>
                                    {
                                        var ed = EditionLoader.Load(currentSettings.Edition);
                                        var props = onlineProps.Count > 0
                                            ? onlineProps
                                            : ed.Board.Tiles.Select(tl => new PropertySnapshot(tl.Position, null, 0, false)).ToList();
                                        var playersWithOwned = onlinePlayers.Select(p =>
                                            p with { OwnedPositions = props.Where(pr => pr.OwnerId == p.Id).Select(pr => pr.Position).ToList() }).ToList();
                                        var view = new GameView(turnNumber, currentPlayerId, ed.Board.Tiles, playersWithOwned, props, 32, 12);
                                        lastOnlineView = view;
                                        app.UpdateState(view, summary, diceToShow);
                                    });
                                }
                                else if (t == "game_ended")
                                {
                                    onlineGameTcs?.TrySetResult();
                                }
                                else if (t == "player_action_required")
                                {
                                    var actionRoomId = root.TryGetProperty("roomId", out var arid) ? arid.GetString() ?? "" : "";
                                    var requestId = root.TryGetProperty("requestId", out var reqId) ? reqId.GetString() ?? "" : "";
                                    var parsedActions = new List<GameAction>();
                                    if (root.TryGetProperty("validActions", out var vaEl) && vaEl.ValueKind == System.Text.Json.JsonValueKind.Array)
                                    {
                                        foreach (var aEl in vaEl.EnumerateArray())
                                        {
                                            var kind = aEl.TryGetProperty("kind", out var k) ? k.GetString() ?? "EndTurn" : "EndTurn";
                                            var pos = aEl.TryGetProperty("position", out var pEl) && pEl.ValueKind == System.Text.Json.JsonValueKind.Number ? pEl.GetInt32() : (int?)null;
                                            var amt = aEl.TryGetProperty("amount", out var amEl) && amEl.ValueKind == System.Text.Json.JsonValueKind.Number ? amEl.GetInt32() : (int?)null;
                                            parsedActions.Add(OnlineActionFormatter.ParseAction(kind, pos, amt));
                                        }
                                    }
                                    if (parsedActions.Count > 0)
                                    {
                                        uiApp.Invoke(() =>
                                        {
                                            var viewForPrompt = lastOnlineView;
                                            if (viewForPrompt is null) return;
                                            if (activeDlg is not null)
                                            {
                                                activeDlg.Visible = false;
                                                activeDlg.RequestStop();
                                            }
                                            if (currentMenuDlg is not null)
                                            {
                                                currentMenuDlg.Visible = false;
                                                currentMenuDlg.RequestStop();
                                            }
                                            var chosenIdx = 0;
                                            var (title, prompt) = TuiDialogs.GetPromptForActions(viewForPrompt, parsedActions);
                                            var (dlg, _) = TuiDialogs.CreateActionDialog(
                                                title,
                                                prompt,
                                                viewForPrompt,
                                                parsedActions,
                                                action =>
                                                {
                                                    var idx = parsedActions.IndexOf(action);
                                                    chosenIdx = idx >= 0 ? idx : 0;
                                                },
                                                app.GetScheme(),
                                                app.StatsTableBottomY);
                                            try { uiApp.Run(dlg); }
                                            finally { dlg.Dispose(); }

                                            _ = Task.Run(async () =>
                                            {
                                                await wsClient.SendAsync(new
                                                {
                                                    type = "player_action_response",
                                                    roomId = actionRoomId,
                                                    requestId,
                                                    actionIndex = chosenIdx,
                                                }, CancellationToken.None);
                                            });
                                        });
                                    }
                                }
                                else if (t == "lobby_chat_message")
                                {
                                    var fromId = root.TryGetProperty("userId", out var fid) ? fid.GetString() : null;
                                    var from = root.GetProperty("from").GetString() ?? "?";
                                    var text = root.GetProperty("text").GetString() ?? "";
                                    var isOwn = myUserId is not null && fromId == myUserId;
                                    uiApp.Invoke(() =>
                                    {
                                        if (appendChatWithOwner is not null)
                                            appendChatWithOwner($"{from}: {text}", isOwn);
                                        else
                                            appendChat?.Invoke($"{from}: {text}");
                                    });
                                }
                            }
                        }
                        if (!lobbyCts.IsCancellationRequested)
                        {
                            isOnlineConnected = false;
                            uiApp.Invoke(() =>
                            {
                                setOnlineStatus?.Invoke(false);
                                activeDlg?.RequestStop();
                            });
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex)
                    {
                        uiApp.Invoke(() => appendChat?.Invoke($"[Error] {ex.Message}"));
                    }
                }, lobbyCts.Token);

                uiApp.Invoke(() =>
                {
                    app.SetDimmed(true);
                    var dlg = TuiDialogs.CreateLobbyDialog(
                        playerName,
                        onSendChat: text => _ = wsClient.SendLobbyChatAsync(text, lobbyCts.Token),
                        onCreateRoom: (name, max, bots, minRank) => _ = wsClient.CreateRoomAsync(
                        name, max, bots, minRank,
                        auctionOnDecline: currentSettings.OnlineRoom?.AuctionOnDecline ?? currentSettings.AuctionOnDecline,
                        doubleGoOnLanding: currentSettings.OnlineRoom?.DoubleGoOnLanding ?? currentSettings.DoubleGoOnLanding,
                        freeParkingPot: currentSettings.OnlineRoom?.FreeParkingPot ?? currentSettings.FreeParkingPot,
                        ct: lobbyCts.Token),
                        onJoinRoom: rid => _ = wsClient.JoinRoomAsync(rid, ct: lobbyCts.Token),
                        out updateLobby,
                        out appendChat,
                        out showRoom,
                        app.GetScheme(),
                        app.StatsTableBottomY,
                        initialSettings: currentSettings,
                        onSaveOnlineSettings: online => SaveConfig(currentSettings with { OnlineRoom = online }),
                        onReady: () => { if (currentRoomId is not null) _ = wsClient.SendAsync(new { type = "set_ready", roomId = currentRoomId, ready = true }, lobbyCts.Token); },
                    onLeaveRoom: () => { if (currentRoomId is { } rid) { _ = wsClient.LeaveRoomAsync(rid, lobbyCts.Token); currentRoomId = null; } },
                    registerAppendChatWithOwner: cb => appendChatWithOwner = cb);
                    activeDlg = dlg;
                try { uiApp.Run(dlg); }
                    finally
                    {
                        _ = Task.Run(async () =>
                        {
                            using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                            await wsClient.CloseAsync(closeCts.Token);
                            lobbyCts.Cancel();
                        });
                        dlg.Dispose();
                        app.SetDimmed(false);
                    }
                });
                continue;
            }

            if (menuChoice == TuiDialogs.MainMenuChoice.Settings)
            {
                uiApp.Invoke(ShowSettings);
                continue;
            }

            var startTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            uiApp.Invoke(() =>
            {
                app.ResetState();
                app.UpdateState(previewView, null, null);
                app.SetDimmed(true);
                var dlg = TuiDialogs.CreateOfflineGameDialog(
                    currentSettings,
                    updated =>
                    {
                        SaveConfig(updated);
                        startTcs.TrySetResult(true);
                    },
                    app.GetScheme(),
                    app.StatsTableBottomY);
                try
                {
                    uiApp.Run(dlg);
                }
                finally
                {
                    dlg.Dispose();
                    app.SetDimmed(false);
                }
                if (!startTcs.Task.IsCompleted)
                    startTcs.TrySetResult(false);
            });

            if (!await startTcs.Task)
                continue;

            var activeEdition = EditionLoader.Load(currentSettings.Edition);
            BoardView.ActiveEditionName = activeEdition.Name;
            BoardView.ActiveCurrencySymbol = activeEdition.CurrencySymbol;
            currentBoard = activeEdition.Board;
            var cc = activeEdition.ChanceCards.ToArray();
            var ch = activeEdition.CommunityChestCards.ToArray();
            Random.Shared.Shuffle(cc);
            Random.Shared.Shuffle(ch);
            Random.Shared.Shuffle(botFactories);

            string[] allBotNames = ["Alice", "Charlie", "Diana", "Edward", "Fiona", "George", "Hannah", "Isaac", "Maria", "Oliver"];
            string[] botTokens = ["🚗", "🐕", "🚢", "🥾", "🎩"];
            var roundPersonas = new List<IPlayerPersona>();
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var h = 0; h < currentSettings.HumanPlayers; h++)
            {
                var pName = currentSettings.HumanNames is not null && h < currentSettings.HumanNames.Length && !string.IsNullOrWhiteSpace(currentSettings.HumanNames[h])
                    ? currentSettings.HumanNames[h].Trim()
                    : h == 0 ? Environment.UserName : $"Player {h + 1}";
                usedNames.Add(pName);
                roundPersonas.Add(h == 0 ? humanPersona : new HumanTuiPersona(uiApp, pName, "🎩", app));
            }
            var availableBotNames = allBotNames.Where(n => !usedNames.Contains(n)).ToArray();
            Random.Shared.Shuffle(availableBotNames);
            for (var b = 0; b < currentSettings.BotPlayers; b++)
                roundPersonas.Add(botFactories[b % botFactories.Length](availableBotNames[b], botTokens[b % botTokens.Length]));

            var currentRules = new GameRules(
                AuctionOnDecline: currentSettings.AuctionOnDecline,
                FreeParkingPot: currentSettings.FreeParkingPot,
                DoubleGoOnLanding: currentSettings.DoubleGoOnLanding);
            var currentEngine = new GameEngine(
                currentBoard,
                new Deck(DeckType.Chance, cc),
                new Deck(DeckType.CommunityChest, ch),
                roundPersonas,
                rules: currentRules,
                renderer: renderer);

            using var gameCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
            app.OnLeaveGame = () =>
            {
                gameCts.Cancel();
                if (uiApp.TopRunnable is { } top && !ReferenceEquals(top, app))
                    uiApp.RequestStop(top);
            };
            try
            {
                IGameDriver driver = new LocalGameDriver(currentEngine);
                await driver.RunAsync(gameCts.Token);
            }
            catch (OperationCanceledException) when (!cts.IsCancellationRequested)
            {
                app.OnLeaveGame = null;
                continue;
            }
            app.OnLeaveGame = null;

            var nextTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            uiApp.Invoke(() => app.ShowGameOverBar(
                onNewGame: () => nextTcs.TrySetResult(true),
                onQuit: () =>
                {
                    nextTcs.TrySetResult(false);
                    uiApp.RequestStop(app);
                }));
            var startNew = await nextTcs.Task;
            if (!startNew)
                break;
        }
    }
    catch (OperationCanceledException)
    {
    }
});

try
{
    uiApp.Run(app);
}
finally
{
    MonopolyTheme.ResetTerminal();
}
cts.Cancel();
return 0;
