using Monopoly.Core.Abstractions;

namespace Monopoly.Core.Tests;

public sealed class InterfacesTests
{
    [Fact]
    public void DiceRoll_ComputesTotalAndIsDouble()
    {
        var nonDouble = new DiceRoll(2, 5);
        Assert.Equal(7, nonDouble.Total);
        Assert.False(nonDouble.IsDouble);

        var dbl = new DiceRoll(4, 4);
        Assert.Equal(8, dbl.Total);
        Assert.True(dbl.IsDouble);
    }

    [Fact]
    public void RandomDiceRoller_ReturnsValidDieValues()
    {
        var roller = new RandomDiceRoller(new Random(42));
        for (var i = 0; i < 30; i++)
        {
            var r = roller.Roll();
            Assert.InRange(r.Die1, 1, 6);
            Assert.InRange(r.Die2, 1, 6);
        }

        var shared = new RandomDiceRoller().Roll();
        Assert.InRange(shared.Die1, 1, 6);
        Assert.InRange(shared.Die2, 1, 6);
    }
}
