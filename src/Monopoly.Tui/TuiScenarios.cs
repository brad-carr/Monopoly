using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Model;

namespace Monopoly.Tui;

public sealed record TuiScenario(
    string Name,
    GameView View,
    IReadOnlyList<GameAction> Actions,
    (int D1, int D2, bool IsDouble, string Roller)? Dice = null,
    string? EventLine = null);

public static class TuiScenarios
{
    public static readonly IReadOnlyList<string> AllNames =
    [
        "buy",
        "jail",
        "tax",
        "auction",
        "raise-funds",
        "incoming-trade",
        "propose-trade",
        "unmortgage",
        "build",
        "mortgage",
    ];

    public static TuiScenario? TryCreate(string name)
    {
        var tiles = UkEditionLoader.LoadBoard().Tiles;
        var bradId = new AccountId(Guid.NewGuid());
        var aliceId = new AccountId(Guid.NewGuid());
        var charlieId = new AccountId(Guid.NewGuid());
        var dianaId = new AccountId(Guid.NewGuid());

        return name.ToLowerInvariant() switch
        {
            "buy" => CreateBuy(tiles, bradId, aliceId, charlieId, dianaId),
            "jail" => CreateJail(tiles, bradId, aliceId, charlieId, dianaId),
            "tax" => CreateTax(tiles, bradId, aliceId, charlieId, dianaId),
            "auction" => CreateAuction(tiles, bradId, aliceId, charlieId, dianaId),
            "raise-funds" => CreateRaiseFunds(tiles, bradId, aliceId, charlieId, dianaId),
            "incoming-trade" => CreateIncomingTrade(tiles, bradId, aliceId, charlieId, dianaId),
            "propose-trade" => CreateProposeTrade(tiles, bradId, aliceId, charlieId, dianaId),
            "unmortgage" => CreateUnmortgage(tiles, bradId, aliceId, charlieId, dianaId),
            "build" => CreateBuild(tiles, bradId, aliceId, charlieId, dianaId),
            "mortgage" => CreateMortgage(tiles, bradId, aliceId, charlieId, dianaId),
            _ => null,
        };
    }

    private static List<AccountSnapshot> BasePlayers(
        AccountId bradId, AccountId aliceId, AccountId charlieId, AccountId dianaId,
        int bradCash = 1200, int bradPos = 1, bool bradJail = false, int bradJailTurns = 0,
        IReadOnlyList<int>? bradOwned = null, IReadOnlyList<int>? aliceOwned = null,
        IReadOnlyList<int>? charlieOwned = null, IReadOnlyList<int>? dianaOwned = null) =>
    [
        new(bradId, "Brad", "🎩", bradCash, bradPos, bradJail, bradJailTurns, 0, false, bradOwned ?? [], Type: AccountType.Player),
        new(aliceId, "Alice", "🚗", 1340, 14, false, 0, 0, false, aliceOwned ?? [], Type: AccountType.Player),
        new(charlieId, "Charlie", "🐕", 980, 24, false, 0, 0, false, charlieOwned ?? [], Type: AccountType.Player),
        new(dianaId, "Diana", "🚢", 1120, 31, false, 0, 0, false, dianaOwned ?? [], Type: AccountType.Player),
    ];

    private static List<PropertySnapshot> Props(
        IReadOnlyList<Tile> tiles,
        params (int Pos, AccountId Owner, int Houses, bool Mortgaged)[] owned)
    {
        var map = owned.ToDictionary(o => o.Pos);
        return tiles.Select(t => map.TryGetValue(t.Position, out var o)
            ? new PropertySnapshot(t.Position, o.Owner, o.Houses, o.Mortgaged)
            : new PropertySnapshot(t.Position, null, 0, false)).ToList();
    }

    private static TuiScenario CreateBuy(
        IReadOnlyList<Tile> tiles, AccountId brad, AccountId alice, AccountId charlie, AccountId diana) =>
        new("buy",
            new GameView(8, brad, tiles,
                BasePlayers(brad, alice, charlie, diana, bradCash: 707, bradPos: 25,
                    bradOwned: [11, 14, 18], aliceOwned: [6, 8, 9], charlieOwned: [21, 26], dianaOwned: [37]),
                Props(tiles,
                    (11, brad, 0, false), (14, brad, 0, false), (18, brad, 0, false),
                    (6, alice, 1, false), (8, alice, 1, false), (9, alice, 1, false),
                    (21, charlie, 0, false), (26, charlie, 0, false), (37, diana, 0, false)),
                29, 12),
            [new GameAction.BuyProperty(25), new GameAction.DeclineProperty(25)],
            (1, 6, false, "Brad"),
            "Brad -> Fenchurch St. Station");

    private static TuiScenario CreateJail(
        IReadOnlyList<Tile> tiles, AccountId brad, AccountId alice, AccountId charlie, AccountId diana) =>
        new("jail",
            new GameView(14, brad, tiles,
                BasePlayers(brad, alice, charlie, diana, bradCash: 650, bradPos: 10, bradJail: true, bradJailTurns: 1,
                    bradOwned: [1, 3]),
                Props(tiles, (1, brad, 0, false), (3, brad, 0, false)),
                32, 12),
            [new GameAction.RollForJailDouble(), new GameAction.PayJailFine(), new GameAction.UseGetOutOfJailFreeCard()],
            (4, 2, false, "Diana"),
            "Brad is in Jail (attempt 1)");

    private static TuiScenario CreateTax(
        IReadOnlyList<Tile> tiles, AccountId brad, AccountId alice, AccountId charlie, AccountId diana) =>
        new("tax",
            new GameView(5, brad, tiles,
                BasePlayers(brad, alice, charlie, diana, bradCash: 1350, bradPos: 4),
                Props(tiles), 32, 12),
            [new GameAction.PayIncomeTaxFlat(200), new GameAction.PayIncomeTaxPercent(135)],
            (3, 1, false, "Brad"),
            "Brad -> Income Tax");

    private static TuiScenario CreateAuction(
        IReadOnlyList<Tile> tiles, AccountId brad, AccountId alice, AccountId charlie, AccountId diana) =>
        new("auction",
            new GameView(19, brad, tiles,
                BasePlayers(brad, alice, charlie, diana, bradCash: 920, bradPos: 39,
                    aliceOwned: [37]),
                Props(tiles, (37, alice, 0, false)), 32, 12),
            [new GameAction.PlaceBid(39, 310, HighBid: 280, HighBidderId: alice), new GameAction.PassAuction(39)],
            (5, 3, false, "Brad"),
            "Auction started for Mayfair");

    private static TuiScenario CreateRaiseFunds(
        IReadOnlyList<Tile> tiles, AccountId brad, AccountId alice, AccountId charlie, AccountId diana) =>
        new("raise-funds",
            new GameView(27, brad, tiles,
                BasePlayers(brad, alice, charlie, diana, bradCash: 120, bradPos: 39,
                    bradOwned: [1, 3, 5, 11, 13, 14, 31, 32, 34]),
                Props(tiles,
                    (1, brad, 2, false), (3, brad, 2, false), (5, brad, 0, false),
                    (11, brad, 0, false), (13, brad, 0, false), (14, brad, 0, false),
                    (31, brad, 5, false), (32, brad, 5, false), (34, brad, 5, false),
                    (39, alice, 5, false)),
                28, 8),
            [
                new GameAction.SellHouse(1),
                new GameAction.SellHouse(3),
                new GameAction.SellHouse(31),
                new GameAction.SellHouse(32),
                new GameAction.SellHouse(34),
                new GameAction.MortgageProperty(5),
                new GameAction.MortgageProperty(11),
                new GameAction.DeclareBankruptcy(Shortfall: 1880),
            ],
            (6, 2, false, "Brad"),
            "Brad owes £2000 rent to Alice on Mayfair (shortfall: £1880)");

    private static TuiScenario CreateIncomingTrade(
        IReadOnlyList<Tile> tiles, AccountId brad, AccountId alice, AccountId charlie, AccountId diana) =>
        new("incoming-trade",
            new GameView(22, brad, tiles,
                BasePlayers(brad, alice, charlie, diana, bradCash: 640, bradPos: 16,
                    bradOwned: [37], aliceOwned: [], dianaOwned: [8, 9, 39]),
                Props(tiles, (8, diana, 0, false), (9, diana, 0, false), (37, brad, 0, false), (39, diana, 0, false)),
                32, 12),
            [
                new GameAction.AcceptTrade(diana, OfferedCash: 357, RequestedCash: 0, OfferedPositions: [8, 9], RequestedPositions: [37]),
                new GameAction.RejectTrade(diana, OfferedCash: 357, RequestedCash: 0, OfferedPositions: [8, 9], RequestedPositions: [37]),
            ],
            (2, 5, false, "Diana"),
            "Diana proposed a trade for Park Lane");

    private static TuiScenario CreateProposeTrade(
        IReadOnlyList<Tile> tiles, AccountId brad, AccountId alice, AccountId charlie, AccountId diana)
    {
        int[] bradOwned = [1, 3, 5, 6, 8, 11, 13, 15, 16, 18, 21, 23, 25, 26];
        int[] aliceOwned = [9, 12, 14, 19, 24, 27, 28, 29, 31, 32, 34, 35, 37, 39];
        var propEntries = bradOwned.Select(p => (p, brad, 0, false))
            .Concat(aliceOwned.Select(p => (p, alice, 0, false)))
            .ToArray();

        return new("propose-trade",
            new GameView(16, brad, tiles,
                BasePlayers(brad, alice, charlie, diana, bradCash: 800, bradPos: 6,
                    bradOwned: bradOwned, aliceOwned: aliceOwned),
                Props(tiles, propEntries),
                32, 12),
            [
                new GameAction.ProposeTrade(alice, OfferedCash: 150, RequestedCash: 0, OfferedPositions: bradOwned, RequestedPositions: aliceOwned),
                new GameAction.EndTurnManagement(),
            ],
            (4, 2, false, "Brad"),
            "Brad's turn to manage properties or trade");
    }

    private static TuiScenario CreateUnmortgage(
        IReadOnlyList<Tile> tiles, AccountId brad, AccountId alice, AccountId charlie, AccountId diana) =>
        new(
            "unmortgage",
            new GameView(
                18,
                brad,
                tiles,
                BasePlayers(brad, alice, charlie, diana, bradCash: 200, bradPos: 12, bradOwned: [1, 5, 11, 37]),
                Props(tiles, (1, brad, 0, true), (5, brad, 0, true), (11, brad, 0, false), (37, brad, 0, true)),
                32, 12),
            [
                new GameAction.UnmortgageProperty(37),
                new GameAction.UnmortgageProperty(1),
                new GameAction.UnmortgageProperty(5),
                new GameAction.MortgageProperty(11),
                new GameAction.EndTurnManagement(),
            ],
            (2, 5, false, "Brad"),
            "Brad's turn — press [U] to unmortgage");

    private static TuiScenario CreateBuild(
        IReadOnlyList<Tile> tiles, AccountId brad, AccountId alice, AccountId charlie, AccountId diana) =>
        new(
            "build",
            new GameView(
                22,
                brad,
                tiles,
                BasePlayers(brad, alice, charlie, diana, bradCash: 5454, bradPos: 12,
                    bradOwned: [6, 8, 9, 11, 13, 14, 16, 18, 19, 21, 23, 24, 26, 27, 29, 31, 32, 34, 37, 39]),
                Props(tiles,
                    (6, brad, 0, false), (8, brad, 0, false), (9, brad, 0, false),
                    (11, brad, 5, false), (13, brad, 5, false), (14, brad, 5, false),
                    (16, brad, 0, false), (18, brad, 0, false), (19, brad, 0, false),
                    (21, brad, 0, false), (23, brad, 0, false), (24, brad, 0, false),
                    (26, brad, 5, false), (27, brad, 5, false), (29, brad, 5, false),
                    (31, brad, 5, false), (32, brad, 5, false), (34, brad, 5, false),
                    (37, brad, 5, false), (39, brad, 5, false)),
                32, 1),
            [
                new GameAction.BuildHouse(6),
                new GameAction.BuildHouse(8),
                new GameAction.BuildHouse(9),
                new GameAction.BuildHouse(16),
                new GameAction.BuildHouse(18),
                new GameAction.BuildHouse(19),
                new GameAction.BuildHouse(21),
                new GameAction.BuildHouse(23),
                new GameAction.BuildHouse(24),
                new GameAction.EndTurnManagement(),
            ],
            (3, 4, false, "Brad"),
            "Brad's turn — press [B] to build houses");

    private static TuiScenario CreateMortgage(
        IReadOnlyList<Tile> tiles, AccountId brad, AccountId alice, AccountId charlie, AccountId diana) =>
        new(
            "mortgage",
            new GameView(
                24,
                brad,
                tiles,
                BasePlayers(brad, alice, charlie, diana, bradCash: 250, bradPos: 12, bradOwned: [1, 5, 11, 14, 24, 37]),
                Props(tiles, (1, brad, 0, false), (5, brad, 0, false), (11, brad, 0, false), (14, brad, 0, false), (24, brad, 0, false), (37, brad, 0, false)),
                32, 12),
            [
                new GameAction.MortgageProperty(1),
                new GameAction.MortgageProperty(5),
                new GameAction.MortgageProperty(11),
                new GameAction.MortgageProperty(14),
                new GameAction.MortgageProperty(24),
                new GameAction.MortgageProperty(37),
                new GameAction.EndTurnManagement(),
            ],
            (5, 2, false, "Brad"),
            "Brad's turn — press [M] to mortgage properties");
}
