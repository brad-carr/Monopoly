namespace Monopoly.Tui;

/// <summary>
/// Loads and saves user configuration in TOML format with separate [offline] and [online] sections.
/// </summary>
public static class ConfigStore
{
    public static TuiDialogs.GameSettings Load(string configPath)
    {
        var auctionOnDecline = false;
        var doubleGoOnLanding = false;
        var freeParkingPot = true;
        var renderDelayMs = 150;
        int? configuredHumans = null;
        int? configuredBots = null;
        string[]? configuredNames = null;
        string[]? configuredBotPersonas = null;
        string? configuredTheme = null;
        string? configuredAlignment = null;
        string? configuredEdition = null;

        string? onlineRoomName = null;
        var onlineMaxPlayers = 4;
        var onlineBotCount = 1;
        var onlineMinRank = 0;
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
                        break;
                    case "alignment" when !string.IsNullOrWhiteSpace(val):
                        configuredAlignment = val;
                        break;
                    case "edition" when !string.IsNullOrWhiteSpace(val):
                        configuredEdition = val;
                        break;
                }
            }
        }

        var defaultHumans = configuredHumans ?? (configuredNames is { Length: > 0 } ? configuredNames.Length : 1);
        var defaultBots = configuredBots ?? Math.Max(0, 4 - defaultHumans);
        return new TuiDialogs.GameSettings(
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
            Edition: configuredEdition ?? Monopoly.Core.Data.EditionLoader.DetectDefaultEdition());
    }

    public static void Save(string configPath, TuiDialogs.GameSettings saved)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        var lines = new List<string>
        {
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
        };
        if (saved.OnlineRoom is { } o)
        {
            lines.Add("");
            lines.Add("[online]");
            lines.Add($"room_name = \"{o.RoomName ?? ""}\"");
            lines.Add($"max_players = {o.MaxPlayers}");
            lines.Add($"bot_count = {o.BotCount}");
            lines.Add($"min_rank = {o.MinRank}");
            lines.Add($"auction_on_decline = {(o.AuctionOnDecline ?? saved.AuctionOnDecline).ToString().ToLowerInvariant()}");
            lines.Add($"double_go_on_landing = {(o.DoubleGoOnLanding ?? saved.DoubleGoOnLanding).ToString().ToLowerInvariant()}");
            lines.Add($"free_parking_pot = {(o.FreeParkingPot ?? saved.FreeParkingPot).ToString().ToLowerInvariant()}");
            lines.Add($"bot_personas = \"{string.Join(", ", o.BotPersonas ?? [])}\"");
        }
        File.WriteAllLines(configPath, lines);
    }
}
