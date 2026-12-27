using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;

namespace Monopoly.Core.Engine;

public abstract record LedgerCommand
{
    public sealed record TransferCash(AccountId FromPlayerId, AccountId? ToPlayerId, int Amount, string Reason = "") : LedgerCommand;
    public sealed record MortgageProperty(AccountId AccountId, int Position) : LedgerCommand;
    public sealed record UnmortgageProperty(AccountId AccountId, int Position) : LedgerCommand;
    public sealed record BuildHouse(AccountId AccountId, int Position) : LedgerCommand;
    public sealed record SellHouse(AccountId AccountId, int Position) : LedgerCommand;
    public sealed record TransferProperty(int Position, AccountId SellerId, AccountId BuyerId, int Price) : LedgerCommand;
    public sealed record TransferCard(AccountId FromPlayerId, AccountId ToPlayerId, Card Card) : LedgerCommand;
    public sealed record DeclareBankruptcy(AccountId DebtorId, AccountId? CreditorId) : LedgerCommand;
}

internal sealed record ApplyResult(
    GameView State,
    IReadOnlyList<GameEvent> Events,
    int Shortfall = 0)
{
    public bool Succeeded => Shortfall == 0;
}

/// <summary>
/// Pure, synchronous, invariant-preserving ledger.
/// Guarantees no player balance ever drops below zero.
/// </summary>
public static class GameLedger
{
    public const int ClassicBankTreasury = 20580;

    /// <summary>
    /// Creates an initial ledger state where the Bank holds all cash (ClassicBankTreasury),
    /// all title deeds, all 32 houses, and all 12 hotels.
    /// </summary>
    internal static GameView CreateInitialWithBank(
        Board board,
        IEnumerable<(AccountId Id, string Name, string Token)> players,
        int bankTreasury = ClassicBankTreasury)
    {
        var bank = new AccountSnapshot(AccountId.Bank, "Bank", "Bank", bankTreasury, -1, false, 0, 0, false,
            board.Tiles.Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility).Select(t => t.Position).ToArray(),
            Type: AccountType.Bank);

        var playerList = new List<AccountSnapshot> { bank };
        foreach (var (id, name, token) in players)
        {
            playerList.Add(new AccountSnapshot(id, name, token, 0, 0, false, 0, 0, false, []));
        }

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(t.Position, AccountId.Bank, 0, false))
            .ToArray();

        return new GameView(0, AccountId.Bank, board.Tiles, playerList, props, 32, 12);
    }

    internal static int TotalCash(GameView state) => state.Players.Sum(p => p.Cash);

    internal static ApplyResult TryApply(GameView state, LedgerCommand command)
    {
        switch (command)
        {
            case LedgerCommand.TransferCash transfer:
            {
                if (transfer.Amount < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(command), transfer.Amount, "Transfer amount cannot be negative.");
                }
                var fromIsImplicitBank = transfer.FromPlayerId.IsBank && !state.Players.Any(p => p.Id.IsBank);
                var from = fromIsImplicitBank ? null : state.GetPlayer(transfer.FromPlayerId);
                if (from is not null && from.Cash < transfer.Amount)
                {
                    return new ApplyResult(state, [], Shortfall: transfer.Amount - from.Cash);
                }

                var players = from is not null
                    ? UpdatePlayer(state.Players, transfer.FromPlayerId, p => p with { Cash = p.Cash - transfer.Amount })
                    : state.Players;
                if (transfer.ToPlayerId is AccountId toId)
                {
                    players = UpdatePlayer(players, toId, p => p with { Cash = p.Cash + transfer.Amount });
                }

                return new ApplyResult(state with { Players = players }, []);
            }

            case LedgerCommand.MortgageProperty mortgage:
            {
                var tile = state.Tiles[mortgage.Position];
                var prop = state.GetProperty(mortgage.Position);
                if (prop.OwnerId != mortgage.AccountId || prop.IsMortgaged || prop.Houses > 0)
                {
                    throw new InvalidOperationException($"Property {tile.Name} cannot be mortgaged.");
                }

                var props = UpdateProperty(state.Properties, mortgage.Position, p => p with { IsMortgaged = true });
                var players = UpdatePlayer(state.Players, mortgage.AccountId, p => p with { Cash = p.Cash + tile.MortgageValue });
                var events = new GameEvent[]
                {
                    new GameEvent.PropertyMortgaged(mortgage.AccountId, tile.Position, tile.Name, tile.MortgageValue)
                };

                return new ApplyResult(state with { Players = players, Properties = props }, events);
            }

            case LedgerCommand.UnmortgageProperty unmortgage:
            {
                var tile = state.Tiles[unmortgage.Position];
                var prop = state.GetProperty(unmortgage.Position);
                if (prop.OwnerId != unmortgage.AccountId || !prop.IsMortgaged)
                {
                    throw new InvalidOperationException($"Property {tile.Name} cannot be unmortgaged.");
                }

                var cost = (int)Math.Ceiling(tile.MortgageValue * 1.1);
                var player = state.GetPlayer(unmortgage.AccountId);
                if (player.Cash < cost)
                {
                    return new ApplyResult(state, [], Shortfall: cost - player.Cash);
                }

                var props = UpdateProperty(state.Properties, unmortgage.Position, p => p with { IsMortgaged = false });
                var players = UpdatePlayer(state.Players, unmortgage.AccountId, p => p with { Cash = p.Cash - cost });
                var events = new GameEvent[]
                {
                    new GameEvent.PropertyUnmortgaged(unmortgage.AccountId, tile.Position, tile.Name, cost)
                };

                return new ApplyResult(state with { Players = players, Properties = props }, events);
            }

            case LedgerCommand.BuildHouse build:
            {
                var tile = state.Tiles[build.Position];
                var prop = state.GetProperty(build.Position);
                if (prop.OwnerId != build.AccountId || prop.IsMortgaged || prop.Houses >= 5)
                {
                    throw new InvalidOperationException($"Cannot build house on {tile.Name}.");
                }

                var isHotel = prop.Houses == 4;
                if (isHotel && state.AvailableHotels <= 0)
                {
                    throw new InvalidOperationException($"No hotels available to build on {tile.Name}.");
                }
                if (!isHotel && state.AvailableHouses <= 0)
                {
                    throw new InvalidOperationException($"No houses available to build on {tile.Name}.");
                }

                var player = state.GetPlayer(build.AccountId);
                if (player.Cash < tile.HouseCost)
                {
                    return new ApplyResult(state, [], Shortfall: tile.HouseCost - player.Cash);
                }

                var availableHouses = isHotel ? state.AvailableHouses + 4 : state.AvailableHouses - 1;
                var availableHotels = isHotel ? state.AvailableHotels - 1 : state.AvailableHotels;
                var props = UpdateProperty(state.Properties, build.Position, p => p with { Houses = p.Houses + 1 });
                var players = UpdatePlayer(state.Players, build.AccountId, p => p with { Cash = p.Cash - tile.HouseCost });
                var events = new GameEvent[]
                {
                    new GameEvent.HouseBuilt(build.AccountId, tile.Position, tile.Name, prop.Houses + 1, tile.HouseCost)
                };

                return new ApplyResult(
                    state with
                    {
                        Players = players,
                        Properties = props,
                        AvailableHouses = availableHouses,
                        AvailableHotels = availableHotels
                    },
                    events);
            }

            case LedgerCommand.SellHouse sell:
            {
                var tile = state.Tiles[sell.Position];
                var prop = state.GetProperty(sell.Position);
                if (prop.OwnerId != sell.AccountId || prop.Houses <= 0)
                {
                    throw new InvalidOperationException($"Cannot sell house on {tile.Name}.");
                }

                var refund = tile.HouseCost / 2;
                if (prop.Houses == 5 && state.AvailableHouses < 4)
                {
                    throw new InvalidOperationException($"Cannot downgrade hotel on {tile.Name}: fewer than 4 houses available in the Bank.");
                }
                var availableHouses = prop.Houses == 5 ? state.AvailableHouses - 4 : state.AvailableHouses + 1;
                var availableHotels = prop.Houses == 5 ? state.AvailableHotels + 1 : state.AvailableHotels;

                var props = UpdateProperty(state.Properties, sell.Position, p => p with { Houses = p.Houses - 1 });
                var players = UpdatePlayer(state.Players, sell.AccountId, p => p with { Cash = p.Cash + refund });
                var events = new GameEvent[]
                {
                    new GameEvent.HouseSold(sell.AccountId, tile.Position, tile.Name, prop.Houses - 1, refund)
                };

                return new ApplyResult(
                    state with
                    {
                        Players = players,
                        Properties = props,
                        AvailableHouses = availableHouses,
                        AvailableHotels = availableHotels
                    },
                    events);
            }

            case LedgerCommand.TransferProperty transfer:
            {
                if (transfer.Price < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(command), transfer.Price, "Property transfer price cannot be negative.");
                }
                var tile = state.Tiles[transfer.Position];
                var prop = state.GetProperty(transfer.Position);
                var sellerIsImplicitBank = transfer.SellerId.IsBank && !state.Players.Any(p => p.Id.IsBank);
                if (prop.OwnerId != transfer.SellerId && !(sellerIsImplicitBank && prop.OwnerId is null))
                {
                    throw new InvalidOperationException($"Seller {transfer.SellerId} does not own {tile.Name}.");
                }
                if (transfer.SellerId == transfer.BuyerId)
                {
                    throw new InvalidOperationException($"Seller and buyer cannot be the same account ({transfer.SellerId}).");
                }
                if (tile.ColorGroup != ColorGroup.None &&
                    state.Tiles.Where(t => t.ColorGroup == tile.ColorGroup).Any(t => state.GetProperty(t.Position).Houses > 0))
                {
                    throw new InvalidOperationException($"Cannot transfer {tile.Name} while buildings exist on its color group.");
                }

                var buyer = state.GetPlayer(transfer.BuyerId);
                if (buyer.Cash < transfer.Price)
                {
                    return new ApplyResult(state, [], Shortfall: transfer.Price - buyer.Cash);
                }

                var players = sellerIsImplicitBank
                    ? state.Players
                    : UpdatePlayer(state.Players, transfer.SellerId, p => p with
                    {
                        Cash = p.Cash + transfer.Price,
                        OwnedPositions = p.OwnedPositions.Where(pos => pos != transfer.Position).ToArray()
                    });
                players = UpdatePlayer(players, transfer.BuyerId, p => p with
                {
                    Cash = p.Cash - transfer.Price,
                    OwnedPositions = p.OwnedPositions.Append(transfer.Position).ToArray()
                });

                var props = UpdateProperty(state.Properties, transfer.Position, p => p with { OwnerId = transfer.BuyerId });
                var events = new GameEvent[]
                {
                    new GameEvent.PropertyPurchased(transfer.BuyerId, transfer.Position, tile.Name, transfer.Price)
                };

                return new ApplyResult(state with { Players = players, Properties = props }, events);
            }

            case LedgerCommand.TransferCard transferCard:
            {
                var fromIsImplicitBank = transferCard.FromPlayerId.IsBank && !state.Players.Any(p => p.Id.IsBank);
                var from = fromIsImplicitBank ? null : state.GetPlayer(transferCard.FromPlayerId);
                if (from is not null && !from.Cards.Contains(transferCard.Card))
                {
                    throw new InvalidOperationException($"Player {from.Name} does not hold card '{transferCard.Card.Id}' ({transferCard.Card.Deck}).");
                }

                var players = from is not null
                    ? UpdatePlayer(state.Players, transferCard.FromPlayerId, p =>
                    {
                        var remaining = p.Cards.ToList();
                        remaining.Remove(transferCard.Card);
                        return p with
                        {
                            OwnedCards = remaining,
                            GetOutOfJailFreeCards = remaining.Count(c => c.Effect == CardEffect.GetOutOfJailFree)
                        };
                    })
                    : state.Players;

                var toIsImplicitBank = transferCard.ToPlayerId.IsBank && !players.Any(p => p.Id.IsBank);
                if (!toIsImplicitBank)
                {
                    // Appends to the rear of the recipient's (or Bank's) card pile.
                    players = UpdatePlayer(players, transferCard.ToPlayerId, p =>
                    {
                        var updated = p.Cards.Append(transferCard.Card).ToArray();
                        return p with
                        {
                            OwnedCards = updated,
                            GetOutOfJailFreeCards = updated.Count(c => c.Effect == CardEffect.GetOutOfJailFree)
                        };
                    });
                }

                return new ApplyResult(state with { Players = players }, []);
            }

            case LedgerCommand.DeclareBankruptcy bankrupt:
            {
                var debtor = state.GetPlayer(bankrupt.DebtorId);
                var players = state.Players.ToList();
                var props = state.Properties.ToList();

                var availableHouses = state.AvailableHouses;
                var availableHotels = state.AvailableHotels;
                if (bankrupt.CreditorId is AccountId creditorId && !creditorId.IsBank && !creditorId.IsFreeParking)
                {
                    var creditorIdx = players.FindIndex(p => p.Id == creditorId);
                    var creditor = players[creditorIdx];
                    var newOwned = creditor.OwnedPositions.Concat(debtor.OwnedPositions).Distinct().ToArray();
                    var newCards = creditor.Cards.Concat(debtor.Cards).ToArray();
                    players[creditorIdx] = creditor with
                    {
                        Cash = creditor.Cash + Math.Max(0, debtor.Cash),
                        OwnedPositions = newOwned,
                        OwnedCards = newCards,
                        GetOutOfJailFreeCards = newCards.Count(c => c.Effect == CardEffect.GetOutOfJailFree)
                    };

                    for (var i = 0; i < props.Count; i++)
                    {
                        if (props[i].OwnerId == debtor.Id)
                        {
                            props[i] = props[i] with { OwnerId = creditorId };
                        }
                    }
                }
                else
                {
                    var bankIdx = players.FindIndex(p => p.Id.IsBank);
                    AccountId? returnedOwnerId = bankIdx >= 0 ? AccountId.Bank : null;
                    var returnedPositions = new List<int>();
                    for (var i = 0; i < props.Count; i++)
                    {
                        if (props[i].OwnerId == debtor.Id)
                        {
                            if (props[i].Houses == 5)
                                availableHotels++;
                            else
                                availableHouses += props[i].Houses;
                            props[i] = props[i] with { OwnerId = returnedOwnerId, Houses = 0, IsMortgaged = false };
                            returnedPositions.Add(props[i].Position);
                        }
                    }

                    if (bankrupt.CreditorId is AccountId { IsFreeParking: true })
                    {
                        var fpIdx = players.FindIndex(p => p.Id.IsFreeParking);
                        if (fpIdx >= 0)
                        {
                            players[fpIdx] = players[fpIdx] with
                            {
                                Cash = players[fpIdx].Cash + Math.Max(0, debtor.Cash)
                            };
                        }
                    }

                    if (bankIdx >= 0)
                    {
                        var bank = players[bankIdx];
                        var returnedCards = bank.Cards.Concat(debtor.Cards).ToArray();
                        players[bankIdx] = bank with
                        {
                            Cash = bankrupt.CreditorId is AccountId { IsFreeParking: true } ? bank.Cash : bank.Cash + Math.Max(0, debtor.Cash),
                            OwnedPositions = bank.OwnedPositions.Concat(returnedPositions).Distinct().ToArray(),
                            OwnedCards = returnedCards,
                            GetOutOfJailFreeCards = returnedCards.Count(c => c.Effect == CardEffect.GetOutOfJailFree)
                        };
                    }
                }

                var debtorIdx = players.FindIndex(p => p.Id == debtor.Id);
                players[debtorIdx] = debtor with
                {
                    Cash = 0,
                    IsBankrupt = true,
                    OwnedPositions = [],
                    OwnedCards = [],
                    GetOutOfJailFreeCards = 0
                };

                var events = new GameEvent[] { new GameEvent.PlayerBankrupt(debtor.Id, bankrupt.CreditorId) };
                return new ApplyResult(state with
                {
                    Players = players,
                    Properties = props,
                    AvailableHouses = availableHouses,
                    AvailableHotels = availableHotels
                }, events);
            }

            default:
                throw new NotSupportedException($"Unsupported ledger command: {command.GetType().Name}");
        }
    }

    private static IReadOnlyList<AccountSnapshot> UpdatePlayer(
        IReadOnlyList<AccountSnapshot> players,
        AccountId id,
        Func<AccountSnapshot, AccountSnapshot> updater) =>
        players.Select(p => p.Id == id ? updater(p) : p).ToArray();

    private static IReadOnlyList<PropertySnapshot> UpdateProperty(
        IReadOnlyList<PropertySnapshot> properties,
        int position,
        Func<PropertySnapshot, PropertySnapshot> updater) =>
        properties.Select(p => p.Position == position ? updater(p) : p).ToArray();
}
