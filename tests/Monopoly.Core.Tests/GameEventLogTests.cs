using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;
using Monopoly.Core.Players;

namespace Monopoly.Core.Tests;

public class GameEventLogTests
{
    private sealed class LoggingRenderer(IGameLogWriter writer) : IGameRenderer
    {
        public Task OnEventAsync(GameEvent gameEvent, GameView view, CancellationToken ct = default)
        {
            var entry = GameEventLog.Deserialize(GameEventLog.SerializeEvent(view.TurnNumber, gameEvent));
            writer.Write(entry);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task InMemoryGameLog_RecordsAndReplaysCompleteGame()
    {
        var rng = new Random(7);
        var log = new InMemoryGameLog();
        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), rng),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), rng),
            [
                new SmartBot("Alice", "Hat", new SmartBotWeights()),
                new CautiousBot("Bob", "Car", minCashReserve: 250)
            ],
            new RandomDiceRoller(rng),
            new LoggingRenderer(log));

        var winnerId = await engine.RunAsync(maxTurns: 300);
        var finalState = engine.CreateView();

        // Replay EVERY logged event to reconstruct the full terminal state
        IGameLogReader reader = log;
        var entries = reader.ReadAll();
        Assert.NotEmpty(entries);

        var replayed = ReplayFromLog(finalState.Tiles, entries);

        Assert.Equal(finalState.TurnNumber, replayed.TurnNumber);
        var expectedPlayers = finalState.Players.Where(p => p.Type == AccountType.Player).ToArray();
        Assert.Equal(expectedPlayers.Length, replayed.Players.Count);
        for (var i = 0; i < expectedPlayers.Length; i++)
        {
            var expected = expectedPlayers[i];
            var actual = replayed.GetPlayer(expected.Id);
            Assert.Equal(expected.Name, actual.Name);
            Assert.Equal(expected.Position, actual.Position);
            Assert.Equal(expected.InJail, actual.InJail);
            Assert.Equal(expected.IsBankrupt, actual.IsBankrupt);
            Assert.Equal(expected.OwnedPositions.OrderBy(p => p), actual.OwnedPositions.OrderBy(p => p));
        }

        foreach (var expectedProp in finalState.Properties)
        {
            var actualProp = replayed.GetProperty(expectedProp.Position);
            Assert.Equal(expectedProp.OwnerId, actualProp.OwnerId);
            Assert.Equal(expectedProp.Houses, actualProp.Houses);
            Assert.Equal(expectedProp.IsMortgaged, actualProp.IsMortgaged);
        }
    }

    private static GameView ReplayFromLog(IReadOnlyList<Tile> tiles, IReadOnlyList<GameLogEntry> entries)
    {
        var players = new Dictionary<AccountId, (string Name, string Token, int Cash, int Position, bool InJail, bool Bankrupt, List<int> Owned)>();
        var order = new List<AccountId>();
        var props = tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .ToDictionary(t => t.Position, _ => (OwnerId: (AccountId?)null, Houses: 0, Mortgaged: false));

        var turn = 0;
        var current = AccountId.Bank;

        static AccountId ReadId(System.Text.Json.JsonElement el, string prop) =>
            new(el.GetProperty(prop).GetProperty("Value").GetGuid());

        foreach (var e in entries.Where(x => x.Kind == "event"))
        {
            turn = e.Turn;
            var d = e.Data;
            switch (e.Type)
            {
                case nameof(GameEvent.GameStarted):
                    foreach (var p in d.GetProperty("Players").EnumerateArray())
                    {
                        var id = new AccountId(p.GetProperty("Id").GetProperty("Value").GetGuid());
                        players[id] = (p.GetProperty("Name").GetString()!, p.GetProperty("Token").GetString()!,
                            p.GetProperty("Cash").GetInt32(), p.GetProperty("Position").GetInt32(),
                            p.GetProperty("InJail").GetBoolean(), p.GetProperty("IsBankrupt").GetBoolean(), []);
                        order.Add(id);
                    }
                    current = order[0];
                    break;

                case nameof(GameEvent.PlayerMoved):
                {
                    var id = ReadId(d, "AccountId");
                    var p = players[id];
                    p.Position = d.GetProperty("ToPosition").GetInt32();
                    if (d.GetProperty("PassedGo").GetBoolean()) p.Cash += 200;
                    players[id] = p;
                    current = id;
                    break;
                }

                case nameof(GameEvent.PropertyPurchased):
                {
                    var id = ReadId(d, "AccountId");
                    var pos = d.GetProperty("Position").GetInt32();
                    var p = players[id];
                    p.Cash -= d.GetProperty("Price").GetInt32();
                    p.Owned.Add(pos);
                    players[id] = p;
                    props[pos] = (id, props[pos].Houses, props[pos].Mortgaged);
                    break;
                }

                case nameof(GameEvent.AuctionWon):
                {
                    var id = ReadId(d, "WinnerId");
                    var pos = d.GetProperty("Position").GetInt32();
                    var p = players[id];
                    p.Cash -= d.GetProperty("Amount").GetInt32();
                    p.Owned.Add(pos);
                    players[id] = p;
                    props[pos] = (id, props[pos].Houses, props[pos].Mortgaged);
                    break;
                }

                case nameof(GameEvent.TradeAccepted):
                {
                    var fromId = ReadId(d, "FromPlayerId");
                    var toId = ReadId(d, "ToPlayerId");
                    var offeredCash = d.GetProperty("OfferedCash").GetInt32();
                    var requestedCash = d.GetProperty("RequestedCash").GetInt32();
                    var fp = players[fromId]; fp.Cash = fp.Cash - offeredCash + requestedCash;
                    var tp = players[toId]; tp.Cash = tp.Cash - requestedCash + offeredCash;
                    if (d.TryGetProperty("OfferedPositions", out var op) && op.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        foreach (var posEl in op.EnumerateArray())
                        {
                            var pos = posEl.GetInt32();
                            fp.Owned.Remove(pos); tp.Owned.Add(pos);
                            props[pos] = (toId, props[pos].Houses, props[pos].Mortgaged);
                        }
                    }
                    if (d.TryGetProperty("RequestedPositions", out var rp) && rp.ValueKind == System.Text.Json.JsonValueKind.Array)
                    {
                        foreach (var posEl in rp.EnumerateArray())
                        {
                            var pos = posEl.GetInt32();
                            tp.Owned.Remove(pos); fp.Owned.Add(pos);
                            props[pos] = (fromId, props[pos].Houses, props[pos].Mortgaged);
                        }
                    }
                    players[fromId] = fp;
                    players[toId] = tp;
                    break;
                }

                case nameof(GameEvent.HouseBuilt):
                {
                    var pos = d.GetProperty("Position").GetInt32();
                    props[pos] = (props[pos].OwnerId, d.GetProperty("NewHouseCount").GetInt32(), props[pos].Mortgaged);
                    break;
                }

                case nameof(GameEvent.HouseSold):
                {
                    var pos = d.GetProperty("Position").GetInt32();
                    props[pos] = (props[pos].OwnerId, d.GetProperty("NewHouseCount").GetInt32(), props[pos].Mortgaged);
                    break;
                }

                case nameof(GameEvent.PropertyMortgaged):
                {
                    var pos = d.GetProperty("Position").GetInt32();
                    props[pos] = (props[pos].OwnerId, props[pos].Houses, true);
                    break;
                }

                case nameof(GameEvent.PropertyUnmortgaged):
                {
                    var pos = d.GetProperty("Position").GetInt32();
                    props[pos] = (props[pos].OwnerId, props[pos].Houses, false);
                    break;
                }

                case nameof(GameEvent.SentToJail):
                {
                    var id = ReadId(d, "AccountId");
                    var p = players[id]; p.Position = Board.JailPosition; p.InJail = true; players[id] = p;
                    break;
                }

                case nameof(GameEvent.ReleasedFromJail):
                {
                    var id = ReadId(d, "AccountId");
                    var p = players[id]; p.InJail = false; players[id] = p;
                    break;
                }

                case nameof(GameEvent.PlayerBankrupt):
                {
                    var debtorId = ReadId(d, "AccountId");
                    var creditorEl = d.GetProperty("CreditorId");
                    AccountId? creditorId = creditorEl.ValueKind == System.Text.Json.JsonValueKind.Object
                        ? new AccountId(creditorEl.GetProperty("Value").GetGuid())
                        : null;
                    var dp = players[debtorId];
                    if (creditorId is AccountId cid)
                    {
                        var cp = players[cid];
                        foreach (var pos in dp.Owned)
                        {
                            props[pos] = (cid, props[pos].Houses, props[pos].Mortgaged);
                            cp.Owned.Add(pos);
                        }
                        players[cid] = cp;
                    }
                    else
                    {
                        foreach (var pos in dp.Owned)
                        {
                            props[pos] = (null, 0, false);
                        }
                    }
                    dp.Owned.Clear();
                    dp.Cash = 0;
                    dp.Bankrupt = true;
                    players[debtorId] = dp;
                    break;
                }
            }
        }

        return new GameView(
            turn,
            current,
            tiles,
            order.Select(id =>
            {
                var p = players[id];
                return new AccountSnapshot(id, p.Name, p.Token, p.Cash, p.Position, p.InJail, 0, 0, p.Bankrupt, p.Owned.ToArray());
            }).ToArray(),
            props.OrderBy(kv => kv.Key).Select(kv => new PropertySnapshot(kv.Key, kv.Value.OwnerId, kv.Value.Houses, kv.Value.Mortgaged)).ToArray(),
            32,
            12);
    }
    [Fact]
    public void EventAndLedgerEntries_RoundTripAsStructuredJsonl()
    {
        var alice = AccountId.New();
        var bob = AccountId.New();
        var charlie = AccountId.New();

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
