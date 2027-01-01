using Monopoly.Core.Data;

namespace Monopoly.Core.Tests;

public sealed class MessageRendererTests
{
    [Fact]
    public void Render_ResolvesCurrencyTileAndPlayerPlaceholders()
    {
        var tiles = new Dictionary<string, string> { ["mayfair"] = "Mayfair", ["go"] = "Go" };
        var players = new Dictionary<string, string> { ["u1"] = "Brad (me)", ["u2"] = "Brad" };

        var actual = MessageRenderer.Render(
            "{player:u1} paid {currency}50 to {player:u2} on {tile:mayfair} (passed {tile:go})",
            currencySymbol: "£",
            tileNames: tiles,
            playerNames: players);

        Assert.Equal("Brad (me) paid £50 to Brad on Mayfair (passed Go)", actual);
    }

    [Fact]
    public void Render_NoPlaceholders_ReturnsOriginal()
    {
        Assert.Equal("Plain text", MessageRenderer.Render("Plain text", "£"));
        Assert.Equal("", MessageRenderer.Render("", "£"));
    }

    [Fact]
    public void Render_UnknownPlaceholders_RemainUntouched()
    {
        var actual = MessageRenderer.Render(
            "{player:missing} landed on {tile:unknown}",
            tileNames: new Dictionary<string, string>(),
            playerNames: new Dictionary<string, string>());

        Assert.Equal("{player:missing} landed on {tile:unknown}", actual);
    }
}
