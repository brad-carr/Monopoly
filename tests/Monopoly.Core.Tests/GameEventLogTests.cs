using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public class GameEventLogTests
{
    [Fact]
    public void EventAndLedgerEntries_RoundTripAsStructuredJsonl()
    {
        var alice = PlayerId.New();
        var bob = PlayerId.New();
        var charlie = PlayerId.New();

        // Grand Opera Night mediator event followed by resulting ledger commands (including bankruptcy)
        var lines = new[]
        {
            GameEventLog.SerializeEvent(12, new GameEvent.CardDrawn(alice, DeckType.CommunityChest, "Grand Opera Night. Collect £50 from every player.")),
            GameEventLog.SerializeLedger(12, new LedgerCommand.TransferCash(bob, alice, 50, "Grand Opera Night")),
            GameEventLog.SerializeLedger(12, new LedgerCommand.MortgageProperty(charlie, 1)),
            GameEventLog.SerializeLedger(12, new LedgerCommand.DeclareBankruptcy(charlie, alice))
        };

        var parsed = lines.Select(GameEventLog.Deserialize).ToArray();

        Assert.Equal("event", parsed[0].Kind);
        Assert.Equal(nameof(GameEvent.CardDrawn), parsed[0].Type);
        Assert.Equal(12, parsed[0].Turn);

        Assert.Equal("ledger", parsed[1].Kind);
        Assert.Equal(nameof(LedgerCommand.TransferCash), parsed[1].Type);
        Assert.Equal(50, parsed[1].Data.GetProperty("Amount").GetInt32());

        Assert.Equal("ledger", parsed[2].Kind);
        Assert.Equal(nameof(LedgerCommand.MortgageProperty), parsed[2].Type);
        Assert.Equal(1, parsed[2].Data.GetProperty("Position").GetInt32());

        Assert.Equal("ledger", parsed[3].Kind);
        Assert.Equal(nameof(LedgerCommand.DeclareBankruptcy), parsed[3].Type);
    }
}
