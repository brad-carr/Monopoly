using System.ComponentModel;
using System.Reflection;
using System.Text;

namespace Monopoly.ConsoleApp;

internal sealed record GameConfig(
    [property: Description("Your display name at the table.")]
    string PlayerName = "Brad",

    [property: Description("Your playing piece. Options: Battleship, Top Hat, Car, Boot, Dog, Thimble, Iron, Wheelbarrow.")]
    string Token = "Battleship",

    [property: Description("Collect Income Tax / Super Tax into the Free Parking pot (awarded on landing).")]
    bool FreeParkingPot = true,

    [property: Description("Collect double GO salary (£400) when landing directly on GO.")]
    bool DoubleGoOnLanding = false,

    [property: Description("Automatically auction unowned properties when a player declines to buy them.")]
    bool AuctionOnDecline = false,

    [property: Description("Offer the classic choice between £200 flat or 10% net worth on Income Tax.")]
    bool ClassicTenPercentIncomeTax = false,

    [property: Description("Delay between rendered board frames in milliseconds (0 = instant).")]
    int RenderDelayMs = 150)
{
    public static GameConfig FromToml(string path)
    {
        var cfg = new GameConfig();
        if (!File.Exists(path)) return cfg;

        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith('['))
                continue;

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;

            var key = line[..eq].Trim().ToLowerInvariant();
            var value = line[(eq + 1)..].Trim().Trim('"');

            cfg = key switch
            {
                "player_name" => cfg with { PlayerName = value },
                "token" => cfg with { Token = value },
                "free_parking_pot" when bool.TryParse(value, out var b) => cfg with { FreeParkingPot = b },
                "double_go_on_landing" when bool.TryParse(value, out var b) => cfg with { DoubleGoOnLanding = b },
                "auction_on_decline" when bool.TryParse(value, out var b) => cfg with { AuctionOnDecline = b },
                "classic_ten_percent_income_tax" when bool.TryParse(value, out var b) => cfg with { ClassicTenPercentIncomeTax = b },
                "render_delay_ms" when int.TryParse(value, out var ms) => cfg with { RenderDelayMs = Math.Max(0, ms) },
                _ => cfg
            };
        }

        return cfg;
    }

    public void SaveToml(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var sb = new StringBuilder();
        sb.AppendLine("# Monopoly (UK Edition) — User Configuration");
        sb.AppendLine("# Uncomment or edit any line below to override its default value.");
        sb.AppendLine();

        foreach (var prop in typeof(GameConfig).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var desc = prop.GetCustomAttribute<DescriptionAttribute>()?.Description;
            if (!string.IsNullOrWhiteSpace(desc))
                sb.AppendLine($"# {desc}");

            var key = ToSnakeCase(prop.Name);
            var rawVal = prop.GetValue(this);
            var formatted = rawVal switch
            {
                string s => $"\"{s}\"",
                bool b => b ? "true" : "false",
                _ => rawVal?.ToString() ?? ""
            };

            sb.AppendLine($"{key} = {formatted}");
            sb.AppendLine();
        }

        File.WriteAllText(path, sb.ToString());
    }

    private static string ToSnakeCase(string name)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0)
                sb.Append('_');
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}
