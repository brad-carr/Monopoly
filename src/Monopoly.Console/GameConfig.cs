namespace Monopoly.ConsoleApp;

internal sealed record GameConfig(
    string PlayerName = "Brad",
    string Token = "Battleship",
    bool FreeParkingPot = true,
    bool AuctionOnDecline = true,
    bool ClassicTenPercentIncomeTax = false,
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
                "auction_on_decline" when bool.TryParse(value, out var b) => cfg with { AuctionOnDecline = b },
                "classic_ten_percent_income_tax" when bool.TryParse(value, out var b) => cfg with { ClassicTenPercentIncomeTax = b },
                "render_delay_ms" when int.TryParse(value, out var ms) => cfg with { RenderDelayMs = Math.Max(0, ms) },
                _ => cfg
            };
        }

        return cfg;
    }
}
