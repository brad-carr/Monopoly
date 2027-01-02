using System.ComponentModel;
using System.Reflection;

namespace Monopoly.Tui;

public enum BoardAlignment
{
    [Description("Align board to the top-left corner.")]
    TopLeft,
    [Description("Align board to the top-right corner.")]
    TopRight,
    [Description("Center board in the terminal.")]
    Centre,
    [Description("Align board to the bottom-left corner.")]
    BottomLeft,
    [Description("Align board to the bottom-right corner.")]
    BottomRight,
}

public enum BotPersonaKind
{
    [Description("Del-boy — The Broker.")]
    DelBoy,
    [Description("Ebenezer Scrooge — The Shark.")]
    Scrooge,
    [Description("Fantastic Mr Fox — The Dealmaker.")]
    MrFox,
    [Description("Suggs — The Builder.")]
    Suggs,
    [Description("Wallace — The Wildcard.")]
    Wallace,
    [Description("Sméagol — The Hoarder.")]
    Smeagol,
}

/// <summary>
/// Declares the TOML section, key name, default value, documentation comment, and optional enum type for a configuration property.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ConfigSettingAttribute(string section, string key, object? defaultValue, string description, Type? enumType = null) : Attribute
{
    public string Section { get; } = section;
    public string Key { get; } = key;
    public object? DefaultValue { get; } = defaultValue;
    public string Description { get; } = description;
    public Type? EnumType { get; } = enumType;
}

/// <summary>
/// Loads and saves user configuration in TOML format with separate [offline] and [online] sections.
/// </summary>
public static class ConfigStore
{
    public const int CurrentVersion = 1;

    public static TuiDialogs.GameSettings Load(string configPath)
    {
        if (!File.Exists(configPath))
            return Load(TextReader.Null);
        using var reader = File.OpenText(configPath);
        return Load(reader);
    }

    public static TuiDialogs.GameSettings Load(TextReader reader)
    {
        var values = new Dictionary<(string Section, string Key), string>();
        var hasOnlineSection = false;

        var section = "";
        while (reader.ReadLine() is { } raw)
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
            var key = line[..eq].Trim().ToLowerInvariant();
            var val = line[(eq + 1)..].Trim().Trim('"');
            values[(section, key)] = val;
        }

        object? ConvertValue(Type targetType, string raw, object? fallback)
        {
            var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
            if (underlying == typeof(int))
                return int.TryParse(raw, out var i) ? i : fallback;
            if (underlying == typeof(bool))
                return bool.TryParse(raw, out var b) ? b : fallback;
            if (underlying == typeof(string[]))
                return string.IsNullOrWhiteSpace(raw)
                    ? fallback
                    : raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (underlying == typeof(string))
                return string.IsNullOrWhiteSpace(raw) ? fallback : raw;
            return fallback;
        }

        TuiDialogs.OnlineRoomSettings? onlineRoom = null;
        if (hasOnlineSection)
        {
            var onlineMaxPlayers = values.TryGetValue(("online", "max_players"), out var mpRaw) && int.TryParse(mpRaw, out var mp) && mp is >= 2 and <= 5 ? mp : 4;
            var onlineBotCount = values.TryGetValue(("online", "bot_count"), out var bcRaw) && int.TryParse(bcRaw, out var bc) && bc is >= 0 and <= 4 ? bc : 1;
            var onlineMinRank = values.TryGetValue(("online", "min_rank"), out var mrRaw) && int.TryParse(mrRaw, out var mr) && mr >= 0 ? mr : 0;
            bool? onlineAuctionOnDecline = values.TryGetValue(("online", "auction_on_decline"), out var oaRaw) && bool.TryParse(oaRaw, out var oa) ? oa : null;
            bool? onlineDoubleGoOnLanding = values.TryGetValue(("online", "double_go_on_landing"), out var odRaw) && bool.TryParse(odRaw, out var od) ? od : null;
            bool? onlineFreeParkingPot = values.TryGetValue(("online", "free_parking_pot"), out var ofRaw) && bool.TryParse(ofRaw, out var ofp) ? ofp : null;
            string[]? onlineBotPersonas = values.TryGetValue(("online", "bot_personas"), out var obpRaw) && !string.IsNullOrWhiteSpace(obpRaw)
                ? obpRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : null;
            string? onlineRoomName = values.TryGetValue(("online", "room_name"), out var rnRaw) && !string.IsNullOrWhiteSpace(rnRaw) ? rnRaw : null;

            onlineRoom = new TuiDialogs.OnlineRoomSettings(
                RoomName: onlineRoomName,
                MaxPlayers: onlineMaxPlayers,
                BotCount: onlineBotCount,
                MinRank: onlineMinRank,
                AuctionOnDecline: onlineAuctionOnDecline,
                DoubleGoOnLanding: onlineDoubleGoOnLanding,
                FreeParkingPot: onlineFreeParkingPot,
                BotPersonas: onlineBotPersonas);
        }

        var settingsType = typeof(TuiDialogs.GameSettings);
        var ctor = settingsType.GetConstructors().First();
        var parameters = ctor.GetParameters();
        var args = new object?[parameters.Length];

        for (var idx = 0; idx < parameters.Length; idx++)
        {
            var param = parameters[idx];
            if (param.Name == nameof(TuiDialogs.GameSettings.OnlineRoom))
            {
                args[idx] = onlineRoom;
                continue;
            }

            var prop = settingsType.GetProperty(param.Name!, BindingFlags.Public | BindingFlags.Instance);
            var attr = prop?.GetCustomAttribute<ConfigSettingAttribute>();
            if (attr is null)
            {
                args[idx] = param.HasDefaultValue ? param.DefaultValue : null;
                continue;
            }

            if (values.TryGetValue((attr.Section, attr.Key), out var rawVal)
                || (attr.Section == "global" && values.TryGetValue(("", attr.Key), out rawVal)))
                args[idx] = ConvertValue(param.ParameterType, rawVal, attr.DefaultValue);
            else
                args[idx] = attr.DefaultValue;
        }

        var loaded = (TuiDialogs.GameSettings)ctor.Invoke(args);
        if (!values.ContainsKey(("global", "edition")) && !values.ContainsKey(("", "edition")))
            loaded = loaded with { Edition = Monopoly.Core.Data.EditionLoader.DetectDefaultEdition() };
        if (!values.ContainsKey(("offline", "human_players")) && loaded.HumanNames is { Length: > 0 })
            loaded = loaded with { HumanPlayers = loaded.HumanNames.Length };
        if (!values.ContainsKey(("offline", "bot_players")))
            loaded = loaded with { BotPlayers = Math.Max(0, 4 - loaded.HumanPlayers) };
        return loaded;
    }

    public static void Save(string configPath, TuiDialogs.GameSettings saved)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        var docs = typeof(TuiDialogs.GameSettings)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Concat(typeof(TuiDialogs.OnlineRoomSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Select(p => p.GetCustomAttribute<ConfigSettingAttribute>())
            .Where(a => a is not null)
            .ToDictionary(a => (a!.Section, a.Key), a => a!);

        void AddSetting(List<string> target, string section, string key, string value)
        {
            if (docs.TryGetValue((section, key), out var attr) && !string.IsNullOrWhiteSpace(attr.Description))
            {
                if (attr.EnumType is { IsEnum: true } enumType)
                {
                    target.Add($"# {attr.Description} Supported values:");
                    var names = Enum.GetNames(enumType);
                    var maxLen = names.Max(n => n.Length);
                    foreach (var name in names)
                    {
                        var field = enumType.GetField(name);
                        var desc = field?.GetCustomAttribute<DescriptionAttribute>()?.Description;
                        target.Add(desc is not null ? $"#   - {name.PadRight(maxLen)}: {desc}" : $"#   - {name}");
                    }
                }
                else
                {
                    target.Add($"# {attr.Description}");
                }
            }
            target.Add($"{key} = {value}");
            target.Add("");
        }

        var lines = new List<string>
        {
            "# Monopoly — User Configuration",
            "# Schema version for future config migrations.",
            $"config_version = {CurrentVersion}",
            "",
            "[global]",
        };
        AddSetting(lines, "global", "edition", $"\"{saved.Edition}\"");
        AddSetting(lines, "global", "human_player_name", $"\"{saved.HumanNames?.FirstOrDefault() ?? Environment.UserName}\"");
        AddSetting(lines, "global", "render_delay_ms", saved.RenderDelayMs.ToString());
        AddSetting(lines, "global", "theme", $"\"{saved.Theme ?? MonopolyTheme.Current.Name}\"");
        AddSetting(lines, "global", "alignment", $"\"{saved.Alignment ?? "Top Left"}\"");
        lines.Add("");
        lines.Add("[offline]");
        AddSetting(lines, "offline", "human_players", saved.HumanPlayers.ToString());
        AddSetting(lines, "offline", "bot_players", saved.BotPlayers.ToString());
        AddSetting(lines, "offline", "bot_personas", $"\"{string.Join(", ", saved.BotPersonas ?? [])}\"");
        AddSetting(lines, "offline", "free_parking_pot", saved.FreeParkingPot.ToString().ToLowerInvariant());
        AddSetting(lines, "offline", "auction_on_decline", saved.AuctionOnDecline.ToString().ToLowerInvariant());
        AddSetting(lines, "offline", "double_go_on_landing", saved.DoubleGoOnLanding.ToString().ToLowerInvariant());
        if (saved.OnlineRoom is { } o)
        {
            lines.Add("");
            lines.Add("[online]");
            AddSetting(lines, "online", "room_name", $"\"{o.RoomName ?? ""}\"");
            AddSetting(lines, "online", "max_players", o.MaxPlayers.ToString());
            AddSetting(lines, "online", "bot_count", o.BotCount.ToString());
            AddSetting(lines, "online", "min_rank", o.MinRank.ToString());
            AddSetting(lines, "online", "auction_on_decline", (o.AuctionOnDecline ?? saved.AuctionOnDecline).ToString().ToLowerInvariant());
            AddSetting(lines, "online", "double_go_on_landing", (o.DoubleGoOnLanding ?? saved.DoubleGoOnLanding).ToString().ToLowerInvariant());
            AddSetting(lines, "online", "free_parking_pot", (o.FreeParkingPot ?? saved.FreeParkingPot).ToString().ToLowerInvariant());
            AddSetting(lines, "online", "bot_personas", $"\"{string.Join(", ", o.BotPersonas ?? [])}\"");
            if (saved.MinHumansForTimeout != 2)
                AddSetting(lines, "online", "min_humans_for_timeout", saved.MinHumansForTimeout.ToString());
        }
        File.WriteAllLines(configPath, lines);
    }
}
