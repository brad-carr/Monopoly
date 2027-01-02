namespace Monopoly.Tui.Tests;

public sealed class ConfigStoreTests
{
    [Fact]
    public void SaveAndLoad_RoundTripsGlobalOfflineAndOnlineSettings()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"monopoly-cfg-{Guid.NewGuid():N}");
        var configPath = Path.Combine(tempDir, "config.toml");
        try
        {
            var expected = new TuiDialogs.GameSettings(
                HumanPlayers: 1,
                BotPlayers: 3,
                AuctionOnDecline: true,
                DoubleGoOnLanding: false,
                FreeParkingPot: true,
                RenderDelayMs: 250,
                HumanNames: ["Alice"],
                Theme: "Midnight",
                Alignment: "Center",
                BotPersonas: ["DelBoy", "Scrooge"],
                OnlineRoom: new TuiDialogs.OnlineRoomSettings(
                    RoomName: "Friday Night",
                    MaxPlayers: 5,
                    BotCount: 2,
                    MinRank: 300,
                    AuctionOnDecline: false,
                    DoubleGoOnLanding: true,
                    FreeParkingPot: false,
                    BotPersonas: ["Scrooge", "DelBoy"]),
                Edition: "us");

            ConfigStore.Save(configPath, expected);
            var writtenLines = File.ReadAllLines(configPath);
            for (var i = 0; i < writtenLines.Length; i++)
            {
                if (writtenLines[i].Contains('='))
                    Assert.True(i > 0 && writtenLines[i - 1].StartsWith("# "), $"Expected doc comment above '{writtenLines[i]}'");
            }
            var fullText = string.Join('\n', writtenLines);
            Assert.Contains("#   - DelBoy : Del-boy — The Broker.", fullText);
            Assert.Contains("#   - Centre     : Center board in the terminal.", fullText);
            var actual = ConfigStore.Load(configPath);

            Assert.Equal(expected.HumanPlayers, actual.HumanPlayers);
            Assert.Equal(expected.BotPlayers, actual.BotPlayers);
            Assert.Equal(expected.AuctionOnDecline, actual.AuctionOnDecline);
            Assert.Equal(expected.DoubleGoOnLanding, actual.DoubleGoOnLanding);
            Assert.Equal(expected.FreeParkingPot, actual.FreeParkingPot);
            Assert.Equal(expected.RenderDelayMs, actual.RenderDelayMs);
            Assert.Equal(expected.HumanNames, actual.HumanNames);
            Assert.Equal(expected.Theme, actual.Theme);
            Assert.Equal(expected.Alignment, actual.Alignment);
            Assert.Equal(expected.BotPersonas, actual.BotPersonas);
            Assert.Equal(expected.Edition, actual.Edition);

            Assert.NotNull(actual.OnlineRoom);
            Assert.Equal("Friday Night", actual.OnlineRoom!.RoomName);
            Assert.Equal(5, actual.OnlineRoom.MaxPlayers);
            Assert.Equal(2, actual.OnlineRoom.BotCount);
            Assert.Equal(300, actual.OnlineRoom.MinRank);
            Assert.False(actual.OnlineRoom.AuctionOnDecline);
            Assert.True(actual.OnlineRoom.DoubleGoOnLanding);
            Assert.False(actual.OnlineRoom.FreeParkingPot);
            Assert.Equal(["Scrooge", "DelBoy"], actual.OnlineRoom.BotPersonas);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Load_FromTextReader_UsesAttributeDefaultsAndAppliesOverrides()
    {
        var defaults = ConfigStore.Load(new StringReader(""));
        Assert.Equal(2, defaults.MinHumansForTimeout);
        Assert.Equal(150, defaults.RenderDelayMs);
        Assert.True(defaults.FreeParkingPot);
        Assert.False(defaults.AuctionOnDecline);

        using var reader = new StringReader("""
            # comment line
            render_delay_ms = 50
            edition = "fr"

            [online]
            min_humans_for_timeout = 1
            """);
        var loaded = ConfigStore.Load(reader);
        Assert.Equal(50, loaded.RenderDelayMs);
        Assert.Equal("fr", loaded.Edition);
        Assert.Equal(1, loaded.MinHumansForTimeout);
        Assert.True(loaded.FreeParkingPot);
    }
}
