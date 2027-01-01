using Monopoly.Core.Model;

namespace Monopoly.Core.Data;

public static class UkEditionLoader
{
    public static Board LoadBoard() =>
        EditionLoader.LoadBoard("uk");

    public static IReadOnlyList<Card> LoadChanceCards() =>
        EditionLoader.LoadChanceCards("uk");

    public static IReadOnlyList<Card> LoadCommunityChestCards() =>
        EditionLoader.LoadCommunityChestCards("uk");
}
