using Monopoly.ConsoleApp;

namespace Monopoly.Core.Tests;

public class HumanConsolePersonaTests
{
    [Fact]
    public void IncomingTradeClearLines_MatchesRenderedLinesForAcceptRejectPrompt()
    {
        // Offer header (2) + offer line (1) + request line (1)
        // + turn header (2) + 2 options (2) + Choose prompt (1) + rejection line (1) = 10
        Assert.Equal(10, HumanConsolePersona.IncomingTradeClearLines(optionCount: 2));
    }
}
