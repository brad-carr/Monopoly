using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Model;

namespace Monopoly.Core.Engine;

public sealed class GameEngine
{
    private const int GoSalary = 200;
    private const int JailFine = 50;
    private const int MaxJailTurns = 3;

    private readonly Board _board;
    private readonly Deck _chanceDeck;
    private readonly Deck _communityChestDeck;
    private readonly IDiceRoller _dice;
    private readonly IGameRenderer _renderer;
    private readonly IGameLogWriter? _logWriter;
    private readonly GameRules _rules;
    private readonly List<MutablePlayerState> _players = [];
    private readonly Dictionary<PlayerId, IPlayerPersona> _personas = [];
    private readonly Dictionary<int, MutablePropertyState> _properties = [];
    private readonly Custodian _custodian;

    private int _availableHouses = 32;
    private int _availableHotels = 12;
    private int _freeParkingPot;
    private int _turnNumber;
    private int _currentPlayerIndex;

    public GameEngine(
        Board board,
        Deck chanceDeck,
        Deck communityChestDeck,
        IEnumerable<IPlayerPersona> personas,
        IDiceRoller? dice = null,
        IGameRenderer? renderer = null,
        GameRules? rules = null,
        IGameLogWriter? logWriter = null)
    {
        _board = board;
        _chanceDeck = chanceDeck;
        _communityChestDeck = communityChestDeck;
        _dice = dice ?? new RandomDiceRoller();
        _renderer = renderer ?? NoOpRenderer.Instance;
        _rules = rules ?? new GameRules();
        _logWriter = logWriter;

        foreach (var tile in _board.Tiles)
        {
            if (tile.Type is TileType.Property or TileType.Station or TileType.Utility)
            {
                _properties[tile.Position] = new MutablePropertyState(tile.Position);
            }
        }

        foreach (var persona in personas)
        {
            var id = PlayerId.New();
            _players.Add(new MutablePlayerState(id, persona.Name, persona.Token));
            _personas[id] = persona;
        }

        if (_players.Count < 2)
        {
            throw new ArgumentException("Monopoly requires at least 2 players.", nameof(personas));
        }

        _custodian = new Custodian(new GameView(
            _turnNumber,
            _players[_currentPlayerIndex].Id,
            _board.Tiles,
            _players.Select(p => p.ToSnapshot()).ToArray(),
            _properties.Values.OrderBy(p => p.Position).Select(p => p.ToSnapshot()).ToArray(),
            _availableHouses,
            _availableHotels,
            _freeParkingPot));
    }

    public GameView CreateView() => new(
        _turnNumber,
        _players[_currentPlayerIndex].Id,
        _board.Tiles,
        _players.Select(p => p.ToSnapshot()).ToArray(),
        _properties.Values.OrderBy(p => p.Position).Select(p => p.ToSnapshot()).ToArray(),
        _availableHouses,
        _availableHotels,
        _freeParkingPot);

    private GameView CreateView(PlayerId actorId) => CreateView() with { CurrentPlayerId = actorId };

    public async Task<PlayerId> RunAsync(int maxTurns = 500, CancellationToken ct = default)
    {
        await _renderer.OnEventAsync(new GameEvent.GameStarted(_players.Select(p => p.ToSnapshot()).ToArray()), CreateView(), ct);

        while (_turnNumber < maxTurns)
        {
            var activePlayers = _players.Where(p => !p.IsBankrupt).ToList();
            if (activePlayers.Count == 1)
            {
                await _renderer.OnEventAsync(new GameEvent.GameEnded(activePlayers[0].Id, _turnNumber), CreateView(), ct);
                return activePlayers[0].Id;
            }

            var player = _players[_currentPlayerIndex];
            if (!player.IsBankrupt)
            {
                _turnNumber++;
                await PlayTurnAsync(player, ct);
            }

            _currentPlayerIndex = (_currentPlayerIndex + 1) % _players.Count;
        }

        var winner = _players.Where(p => !p.IsBankrupt).OrderByDescending(p => p.Cash).First();
        await _renderer.OnEventAsync(new GameEvent.GameEnded(winner.Id, _turnNumber), CreateView(), ct);
        return winner.Id;
    }

    private async Task PlayTurnAsync(MutablePlayerState player, CancellationToken ct)
    {
        await _renderer.OnEventAsync(new GameEvent.TurnStarted(_turnNumber, player.Id), CreateView(), ct);

        await ManagePropertiesAsync(player, ct);

        var consecutiveDoubles = 0;
        while (!player.IsBankrupt)
        {
            if (player.InJail)
            {
                var released = await HandleJailTurnAsync(player, ct);
                if (!released)
                {
                    return;
                }
            }

            var roll = _dice.Roll();
            await _renderer.OnEventAsync(new GameEvent.DiceRolled(player.Id, roll.Die1, roll.Die2, roll.IsDouble), CreateView(), ct);

            if (roll.IsDouble)
            {
                consecutiveDoubles++;
                if (consecutiveDoubles == 3)
                {
                    await SendToJailAsync(player, ct);
                    return;
                }
            }

            await MovePlayerAsync(player, roll.Total, roll.Total, ct);

            if (!roll.IsDouble || player.InJail || player.IsBankrupt)
            {
                return;
            }
        }
    }

    private async Task<bool> HandleJailTurnAsync(MutablePlayerState player, CancellationToken ct)
    {
        var actions = new List<GameAction> { new GameAction.RollForJailDouble() };
        if (player.HoldsGetOutOfJailCard)
        {
            actions.Add(new GameAction.UseGetOutOfJailFreeCard());
        }
        if (player.Cash >= JailFine)
        {
            actions.Add(new GameAction.PayJailFine());
        }

        var choice = await _personas[player.Id].ChooseActionAsync(CreateView(), actions, ct);
        switch (choice)
        {
            case GameAction.UseGetOutOfJailFreeCard when player.HoldsGetOutOfJailCard:
                var jailCard = player.OwnedCards.FirstOrDefault(c => c.Effect == CardEffect.GetOutOfJailFree);
                if (jailCard is not null)
                {
                    SyncFromView(TryApplyAndLog(new LedgerCommand.TransferCard(player.Id, PlayerId.Bank, jailCard)).State);
                    (jailCard.Deck == DeckType.Chance ? _chanceDeck : _communityChestDeck).ReturnToBottom(jailCard);
                }
                else
                {
                    player.GetOutOfJailFreeCards--;
                }
                player.InJail = false;
                player.JailTurns = 0;
                _custodian.ReleaseFromJail(player.Id);
                await _renderer.OnEventAsync(new GameEvent.ReleasedFromJail(player.Id, "Used Get Out of Jail Free card"), CreateView(), ct);
                return true;

            case GameAction.PayJailFine when player.Cash >= JailFine:
                SyncFromView(TryApplyAndLog(new LedgerCommand.TransferCash(player.Id, null, JailFine, "Jail fine")).State);
                player.InJail = false;
                player.JailTurns = 0;
                _custodian.ReleaseFromJail(player.Id);
                await _renderer.OnEventAsync(new GameEvent.ReleasedFromJail(player.Id, "Paid £50 fine"), CreateView(), ct);
                return true;

            default:
                var roll = _dice.Roll();
                await _renderer.OnEventAsync(new GameEvent.DiceRolled(player.Id, roll.Die1, roll.Die2, roll.IsDouble), CreateView(), ct);
                if (roll.IsDouble)
                {
                    player.InJail = false;
                    player.JailTurns = 0;
                    _custodian.ReleaseFromJail(player.Id);
                    await _renderer.OnEventAsync(new GameEvent.ReleasedFromJail(player.Id, "Rolled a double"), CreateView(), ct);
                    await MovePlayerAsync(player, roll.Total, roll.Total, ct);
                    return false;
                }

                player.JailTurns++;
                _custodian.IncrementJailTurn(player.Id);
                if (player.JailTurns >= MaxJailTurns)
                {
                    await ChargePlayerAsync(player, JailFine, null, ct);
                    if (!player.IsBankrupt)
                    {
                        player.InJail = false;
                        player.JailTurns = 0;
                        _custodian.ReleaseFromJail(player.Id);
                        await _renderer.OnEventAsync(new GameEvent.ReleasedFromJail(player.Id, "Paid £50 after 3 turns"), CreateView(), ct);
                        await MovePlayerAsync(player, roll.Total, roll.Total, ct);
                    }
                }
                return false;
        }
    }

    private async Task MovePlayerAsync(MutablePlayerState player, int steps, int lastDiceTotal, CancellationToken ct)
    {
        var from = player.Position;
        var raw = from + steps;
        var passedGo = steps > 0 && raw >= Board.TileCount;
        var to = ((raw % Board.TileCount) + Board.TileCount) % Board.TileCount;
        player.Position = to;
        _custodian.MovePlayer(player.Id, to);

        if (passedGo)
        {
            SyncFromView(TryApplyAndLog(new LedgerCommand.TransferCash(PlayerId.Bank, player.Id, GoSalary, "Passed Go")).State);
        }

        await _renderer.OnEventAsync(new GameEvent.PlayerMoved(player.Id, from, to, passedGo), CreateView(), ct);
        await ResolveLandingAsync(player, _board.GetTile(to), lastDiceTotal, ct);
    }

    private async Task MovePlayerToAsync(MutablePlayerState player, int targetPosition, bool collectGo, int lastDiceTotal, CancellationToken ct)
    {
        var from = player.Position;
        var passedGo = collectGo && targetPosition < from;
        player.Position = targetPosition;
        _custodian.MovePlayer(player.Id, targetPosition);

        if (passedGo || (collectGo && targetPosition == Board.GoPosition && from != Board.GoPosition))
        {
            SyncFromView(TryApplyAndLog(new LedgerCommand.TransferCash(PlayerId.Bank, player.Id, GoSalary, "Passed Go")).State);
            passedGo = true;
        }

        await _renderer.OnEventAsync(new GameEvent.PlayerMoved(player.Id, from, targetPosition, passedGo), CreateView(), ct);
        await ResolveLandingAsync(player, _board.GetTile(targetPosition), lastDiceTotal, ct);
    }

    private async Task ResolveLandingAsync(MutablePlayerState player, Tile tile, int lastDiceTotal, CancellationToken ct)
    {
        switch (tile.Type)
        {
            case TileType.Property or TileType.Station or TileType.Utility:
                await ResolveOwnableTileAsync(player, tile, lastDiceTotal, ct);
                break;

            case TileType.Tax:
                var taxAmount = tile.TaxAmount;
                if (_rules.ClassicTenPercentIncomeTax && tile.Id == "income_tax")
                {
                    var worth = player.Cash + player.OwnedPositions.Sum(pos =>
                        _board.GetTile(pos).Price + (_properties[pos].Houses * _board.GetTile(pos).HouseCost));
                    var percentAmount = (int)Math.Ceiling(worth * 0.10);
                    var taxChoice = await _personas[player.Id].ChooseActionAsync(
                        CreateView(),
                        [new GameAction.PayIncomeTaxFlat(tile.TaxAmount), new GameAction.PayIncomeTaxPercent(percentAmount)],
                        ct);
                    taxAmount = taxChoice is GameAction.PayIncomeTaxPercent p ? p.Amount : tile.TaxAmount;
                }
                if (_rules.FreeParkingPot)
                {
                    _custodian.AddToFreeParkingPot(taxAmount);
                    _freeParkingPot = _custodian.Current.FreeParkingPot;
                }
                await _renderer.OnEventAsync(new GameEvent.TaxPaid(player.Id, tile.Position, tile.Name, taxAmount), CreateView(), ct);
                await ChargePlayerAsync(player, taxAmount, null, ct);
                break;

            case TileType.FreeParking:
                if (_rules.FreeParkingPot && _custodian.Current.FreeParkingPot > 0)
                {
                    var pot = _custodian.ClearFreeParkingPot();
                    _freeParkingPot = 0;
                    SyncFromView(TryApplyAndLog(new LedgerCommand.TransferCash(PlayerId.Bank, player.Id, pot, "Free Parking pot")).State);
                    await _renderer.OnEventAsync(new GameEvent.FreeParkingCollected(player.Id, pot), CreateView(), ct);
                }
                break;

            case TileType.Chance:
                await DrawAndApplyCardAsync(player, _chanceDeck, lastDiceTotal, ct);
                break;

            case TileType.CommunityChest:
                await DrawAndApplyCardAsync(player, _communityChestDeck, lastDiceTotal, ct);
                break;

            case TileType.GoToJail:
                await SendToJailAsync(player, ct);
                break;
        }
    }

    private async Task ResolveOwnableTileAsync(MutablePlayerState player, Tile tile, int lastDiceTotal, CancellationToken ct)
    {
        var property = _properties[tile.Position];
        if (property.OwnerId is null)
        {
            var actions = new List<GameAction> { new GameAction.DeclineProperty(tile.Position) };
            if (player.Cash >= tile.Price)
            {
                actions.Insert(0, new GameAction.BuyProperty(tile.Position));
            }

            var choice = await _personas[player.Id].ChooseActionAsync(CreateView(), actions, ct);
            if (choice is GameAction.BuyProperty && player.Cash >= tile.Price)
            {
                SyncFromView(TryApplyAndLog(new LedgerCommand.TransferProperty(tile.Position, PlayerId.Bank, player.Id, tile.Price)).State);
                await _renderer.OnEventAsync(new GameEvent.PropertyPurchased(player.Id, tile.Position, tile.Name, tile.Price), CreateView(), ct);
            }
            else
            {
                await _renderer.OnEventAsync(new GameEvent.PropertyDeclined(player.Id, tile.Position, tile.Name), CreateView(), ct);
                if (_rules.AuctionOnDecline)
                {
                    await RunAuctionAsync(tile, ct);
                }
            }
            return;
        }

        if (property.OwnerId == player.Id || property.IsMortgaged)
        {
            return;
        }

        var owner = _players.First(p => p.Id == property.OwnerId);
        var rent = CalculateRent(tile, property, owner, lastDiceTotal);
        await _renderer.OnEventAsync(new GameEvent.RentPaid(player.Id, owner.Id, tile.Position, tile.Name, rent), CreateView(), ct);
        await ChargePlayerAsync(player, rent, owner, ct);
    }

    private int CalculateRent(Tile tile, MutablePropertyState property, MutablePlayerState owner, int lastDiceTotal) =>
        tile.Type switch
        {
            TileType.Station => tile.Rent![Math.Clamp(CountOwnedOfType(owner, TileType.Station) - 1, 0, 3)],
            TileType.Utility => CountOwnedOfType(owner, TileType.Utility) >= 2 ? lastDiceTotal * 10 : lastDiceTotal * 4,
            TileType.Property when property.Houses > 0 => tile.Rent![Math.Clamp(property.Houses, 1, 5)],
            TileType.Property => HasColorMonopoly(owner, tile.ColorGroup) ? tile.Rent![0] * 2 : tile.Rent![0],
            _ => 0
        };

    private int CountOwnedOfType(MutablePlayerState owner, TileType type) =>
        owner.OwnedPositions.Count(pos => _board.GetTile(pos).Type == type);

    private bool HasColorMonopoly(MutablePlayerState owner, ColorGroup group) =>
        group != ColorGroup.None &&
        _board.GetColorGroup(group).All(t => _properties[t.Position].OwnerId == owner.Id);

    private async Task DrawAndApplyCardAsync(MutablePlayerState player, Deck deck, int lastDiceTotal, CancellationToken ct)
    {
        var card = deck.Draw();
        await _renderer.OnEventAsync(new GameEvent.CardDrawn(player.Id, deck.Type, card.Text), CreateView(), ct);

        switch (card.Effect)
        {
            case CardEffect.MoveTo when card.TargetPosition is int target:
                await MovePlayerToAsync(player, target, collectGo: true, lastDiceTotal, ct);
                break;

            case CardEffect.MoveRelative:
                await MovePlayerAsync(player, card.Amount, lastDiceTotal, ct);
                break;

            case CardEffect.GoToJail:
                await SendToJailAsync(player, ct);
                break;

            case CardEffect.GetOutOfJailFree:
                SyncFromView(TryApplyAndLog(new LedgerCommand.TransferCard(PlayerId.Bank, player.Id, card)).State);
                break;

            case CardEffect.Receive:
                SyncFromView(TryApplyAndLog(new LedgerCommand.TransferCash(PlayerId.Bank, player.Id, card.Amount, card.Text)).State);
                break;

            case CardEffect.Pay:
                await ChargePlayerAsync(player, card.Amount, null, ct);
                break;

            case CardEffect.ReceiveFromEachPlayer:
                foreach (var other in _players.Where(p => p.Id != player.Id && !p.IsBankrupt))
                {
                    await ChargePlayerAsync(other, card.Amount, player, ct);
                }
                break;

            case CardEffect.PayEachPlayer:
                foreach (var other in _players.Where(p => p.Id != player.Id && !p.IsBankrupt))
                {
                    await ChargePlayerAsync(player, card.Amount, other, ct);
                }
                break;

            case CardEffect.Repairs:
                var houses = player.OwnedPositions.Sum(pos => _properties[pos].Houses is > 0 and < 5 ? _properties[pos].Houses : 0);
                var hotels = player.OwnedPositions.Count(pos => _properties[pos].Houses == 5);
                var total = (houses * card.PerHouse) + (hotels * card.PerHotel);
                if (total > 0)
                {
                    await ChargePlayerAsync(player, total, null, ct);
                }
                break;
        }
    }

    private async Task SendToJailAsync(MutablePlayerState player, CancellationToken ct)
    {
        player.Position = Board.JailPosition;
        player.InJail = true;
        player.JailTurns = 0;
        _custodian.SendToJail(player.Id);
        await _renderer.OnEventAsync(new GameEvent.SentToJail(player.Id), CreateView(), ct);
    }

    private static int UnmortgageCost(Tile tile) => (int)Math.Ceiling(tile.MortgageValue * 1.1);

    private bool CanBuildHouse(MutablePlayerState player, int position)
    {
        var tile = _board.GetTile(position);
        if (tile.Type != TileType.Property || tile.ColorGroup == ColorGroup.None)
            return false;

        var prop = _properties[position];
        if (prop.OwnerId != player.Id || prop.IsMortgaged || prop.Houses >= 5)
            return false;

        if (player.Cash < tile.HouseCost)
            return false;

        if (!HasColorMonopoly(player, tile.ColorGroup))
            return false;

        var groupTiles = _board.GetColorGroup(tile.ColorGroup);
        if (groupTiles.Any(t => _properties[t.Position].IsMortgaged))
            return false;

        var minHouses = groupTiles.Min(t => _properties[t.Position].Houses);
        if (prop.Houses > minHouses)
            return false;

        return prop.Houses == 4 ? _availableHotels > 0 : _availableHouses > 0;
    }

    private bool CanSellHouse(MutablePlayerState player, int position)
    {
        var tile = _board.GetTile(position);
        if (tile.Type != TileType.Property || tile.ColorGroup == ColorGroup.None)
            return false;

        var prop = _properties[position];
        if (prop.OwnerId != player.Id || prop.Houses <= 0)
            return false;

        var maxHouses = _board.GetColorGroup(tile.ColorGroup).Max(t => _properties[t.Position].Houses);
        return prop.Houses == maxHouses;
    }

    private bool CanMortgage(MutablePlayerState player, int position)
    {
        var tile = _board.GetTile(position);
        var prop = _properties[position];
        if (prop.OwnerId != player.Id || prop.IsMortgaged || prop.Houses > 0)
            return false;

        if (tile.Type == TileType.Property && tile.ColorGroup != ColorGroup.None)
        {
            if (_board.GetColorGroup(tile.ColorGroup).Any(t => _properties[t.Position].Houses > 0))
                return false;
        }

        return true;
    }

    private bool CanUnmortgage(MutablePlayerState player, int position)
    {
        var tile = _board.GetTile(position);
        var prop = _properties[position];
        return prop.OwnerId == player.Id && prop.IsMortgaged && player.Cash >= UnmortgageCost(tile);
    }

    private async Task ManagePropertiesAsync(MutablePlayerState player, CancellationToken ct)
    {
        while (!player.IsBankrupt)
        {
            var actions = new List<GameAction>();
            foreach (var pos in player.OwnedPositions.OrderBy(p => p))
            {
                if (CanBuildHouse(player, pos))
                    actions.Add(new GameAction.BuildHouse(pos));
                if (CanUnmortgage(player, pos))
                    actions.Add(new GameAction.UnmortgageProperty(pos));
                if (CanSellHouse(player, pos))
                    actions.Add(new GameAction.SellHouse(pos));
                if (CanMortgage(player, pos))
                    actions.Add(new GameAction.MortgageProperty(pos));
            }

            if (actions.Count == 0 && !CanProposeAnyTrade(player))
                return;

            actions.Add(new GameAction.EndTurnManagement());
            var choice = await _personas[player.Id].ChooseActionAsync(CreateView(), actions, ct);
            if (choice is GameAction.EndTurnManagement)
                return;

            await ApplyManagementActionAsync(player, choice, ct);
        }
    }

    private async Task RunAuctionAsync(Tile tile, CancellationToken ct)
    {
        var activeBidders = _players.Where(p => !p.IsBankrupt).ToList();
        if (activeBidders.Count == 0)
        {
            return;
        }

        await _renderer.OnEventAsync(new GameEvent.AuctionStarted(tile.Position, tile.Name), CreateView(), ct);

        var currentBid = 0;
        MutablePlayerState? highestBidder = null;
        var stillIn = activeBidders.ToList();
        var idx = 0;

        while (stillIn.Count > 1 || (stillIn.Count == 1 && highestBidder is null))
        {
            var bidder = stillIn[idx % stillIn.Count];
            var nextBid = currentBid + _rules.AuctionMinIncrement;
            var actions = new List<GameAction> { new GameAction.PassAuction(tile.Position) };
            if (bidder.Cash >= nextBid)
            {
                actions.Insert(0, new GameAction.PlaceBid(tile.Position, nextBid));
            }

            var choice = await _personas[bidder.Id].ChooseActionAsync(CreateView(bidder.Id), actions, ct);
            if (choice is GameAction.PlaceBid bid && bidder.Cash >= bid.Amount && bid.Amount > currentBid)
            {
                currentBid = bid.Amount;
                highestBidder = bidder;
                await _renderer.OnEventAsync(new GameEvent.BidPlaced(bidder.Id, tile.Position, currentBid), CreateView(), ct);
                idx = (idx + 1) % stillIn.Count;
            }
            else
            {
                stillIn.RemoveAt(idx % stillIn.Count);
                if (stillIn.Count == 0)
                {
                    break;
                }
                idx %= stillIn.Count;
            }
        }

        if (highestBidder is not null)
        {
            SyncFromView(TryApplyAndLog(new LedgerCommand.TransferProperty(tile.Position, PlayerId.Bank, highestBidder.Id, currentBid)).State);
            await _renderer.OnEventAsync(new GameEvent.AuctionWon(highestBidder.Id, tile.Position, tile.Name, currentBid), CreateView(), ct);
        }
        else
        {
            await _renderer.OnEventAsync(new GameEvent.AuctionNoSale(tile.Position, tile.Name), CreateView(), ct);
        }
    }

    public async Task<bool> ProposeTradeAsync(
        PlayerId fromPlayerId,
        GameAction.ProposeTrade trade,
        CancellationToken ct = default)
    {
        var from = _players.FirstOrDefault(p => p.Id == fromPlayerId && !p.IsBankrupt);
        var to = _players.FirstOrDefault(p => p.Id == trade.TargetPlayerId && !p.IsBankrupt);
        if (from is null || to is null || from.Id == to.Id)
            return false;

        if (from.Cash < trade.OfferedCash || to.Cash < trade.RequestedCash)
            return false;

        bool HasBuildingsInColorGroup(int pos)
        {
            var group = _board.GetTile(pos).ColorGroup;
            return group != ColorGroup.None &&
                _board.Tiles.Where(t => t.ColorGroup == group).Any(t => _properties[t.Position].Houses > 0);
        }

        if (trade.OfferedPositions.Any(pos => _properties[pos].OwnerId != from.Id || HasBuildingsInColorGroup(pos)))
            return false;

        if (trade.RequestedPositions.Any(pos => _properties[pos].OwnerId != to.Id || HasBuildingsInColorGroup(pos)))
            return false;

        var response = await _personas[to.Id].ChooseActionAsync(
            CreateView(to.Id),
            [
                new GameAction.AcceptTrade(from.Id, trade.OfferedCash, trade.RequestedCash, trade.OfferedPositions, trade.RequestedPositions),
                new GameAction.RejectTrade(from.Id, trade.OfferedCash, trade.RequestedCash, trade.OfferedPositions, trade.RequestedPositions)
            ],
            ct);

        if (response is not GameAction.AcceptTrade)
        {
            await _renderer.OnEventAsync(new GameEvent.TradeRejected(
                from.Id, to.Id, trade.OfferedCash, trade.RequestedCash, trade.OfferedPositions, trade.RequestedPositions), CreateView(), ct);
            return false;
        }

        var netCash = trade.OfferedCash - trade.RequestedCash;
        if (netCash > 0)
        {
            SyncFromView(TryApplyAndLog(new LedgerCommand.TransferCash(from.Id, to.Id, netCash, "Trade cash")).State);
        }
        else if (netCash < 0)
        {
            SyncFromView(TryApplyAndLog(new LedgerCommand.TransferCash(to.Id, from.Id, -netCash, "Trade cash")).State);
        }

        foreach (var pos in trade.OfferedPositions)
        {
            SyncFromView(TryApplyAndLog(new LedgerCommand.TransferProperty(pos, from.Id, to.Id, 0)).State);
        }

        foreach (var pos in trade.RequestedPositions)
        {
            SyncFromView(TryApplyAndLog(new LedgerCommand.TransferProperty(pos, to.Id, from.Id, 0)).State);
        }

        await _renderer.OnEventAsync(new GameEvent.TradeAccepted(
            from.Id, to.Id, trade.OfferedCash, trade.RequestedCash, trade.OfferedPositions, trade.RequestedPositions), CreateView(), ct);
        return true;
    }

    private bool CanProposeAnyTrade(MutablePlayerState player) =>
        _players.Any(p => p.Id != player.Id && !p.IsBankrupt &&
            (p.OwnedPositions.Any(pos => _properties[pos].Houses == 0) || player.OwnedPositions.Any(pos => _properties[pos].Houses == 0)));

    private async Task ApplyManagementActionAsync(MutablePlayerState player, GameAction action, CancellationToken ct)
    {
        switch (action)
        {
            case GameAction.ProposeTrade trade:
                await ProposeTradeAsync(player.Id, trade, ct);
                break;
            case GameAction.BuildHouse b when CanBuildHouse(player, b.Position):
            {
                var result = TryApplyAndLog(new LedgerCommand.BuildHouse(player.Id, b.Position));
                SyncFromView(result.State);
                foreach (var ev in result.Events)
                    await _renderer.OnEventAsync(ev, CreateView(), ct);
                break;
            }

            case GameAction.SellHouse s when CanSellHouse(player, s.Position):
            {
                var result = TryApplyAndLog(new LedgerCommand.SellHouse(player.Id, s.Position));
                SyncFromView(result.State);
                foreach (var ev in result.Events)
                    await _renderer.OnEventAsync(ev, CreateView(), ct);
                break;
            }

            case GameAction.MortgageProperty m when CanMortgage(player, m.Position):
            {
                var result = TryApplyAndLog(new LedgerCommand.MortgageProperty(player.Id, m.Position));
                SyncFromView(result.State);
                foreach (var ev in result.Events)
                    await _renderer.OnEventAsync(ev, CreateView(), ct);
                break;
            }

            case GameAction.UnmortgageProperty u when CanUnmortgage(player, u.Position):
            {
                var result = TryApplyAndLog(new LedgerCommand.UnmortgageProperty(player.Id, u.Position));
                if (result.Succeeded)
                {
                    SyncFromView(result.State);
                    foreach (var ev in result.Events)
                        await _renderer.OnEventAsync(ev, CreateView(), ct);
                }
                break;
            }
        }
    }

    private ApplyResult TryApplyAndLog(LedgerCommand command)
    {
        var result = _custodian.TryApply(command);
        if (result.Succeeded && _logWriter is not null)
        {
            var entry = GameEventLog.Deserialize(GameEventLog.SerializeLedger(_turnNumber, command));
            _logWriter.Write(entry);
        }
        return result;
    }

    private void SyncFromView(GameView state)
    {
        _availableHouses = state.AvailableHouses;
        _availableHotels = state.AvailableHotels;
        _freeParkingPot = state.FreeParkingPot;

        foreach (var snap in state.Players)
        {
            var p = _players.First(x => x.Id == snap.Id);
            p.Cash = snap.Cash;
            p.Position = snap.Position;
            p.InJail = snap.InJail;
            p.JailTurns = snap.JailTurns;
            p.GetOutOfJailFreeCards = snap.GetOutOfJailFreeCards;
            if (snap.OwnedCards is not null)
            {
                p.OwnedCards.Clear();
                p.OwnedCards.AddRange(snap.OwnedCards);
            }
            p.IsBankrupt = snap.IsBankrupt;
            p.OwnedPositions.Clear();
            p.OwnedPositions.AddRange(snap.OwnedPositions);
        }

        foreach (var propSnap in state.Properties)
        {
            var prop = _properties[propSnap.Position];
            prop.OwnerId = propSnap.OwnerId;
            prop.Houses = propSnap.Houses;
            prop.IsMortgaged = propSnap.IsMortgaged;
        }
    }

    private async Task ChargePlayerAsync(MutablePlayerState player, int amount, MutablePlayerState? creditor, CancellationToken ct)
    {
        // Mediator loop: attempt TransferCash on the ledger; if Shortfall > 0, let the player raise funds
        while (true)
        {
            var attempt = TryApplyAndLog(new LedgerCommand.TransferCash(player.Id, creditor?.Id, amount));
            if (attempt.Succeeded)
            {
                SyncFromView(attempt.State);
                return;
            }

            var liquidationActions = new List<GameAction>();
            foreach (var pos in player.OwnedPositions.OrderBy(p => p))
            {
                if (CanSellHouse(player, pos))
                    liquidationActions.Add(new GameAction.SellHouse(pos));
                if (CanMortgage(player, pos))
                    liquidationActions.Add(new GameAction.MortgageProperty(pos));
            }

            if (liquidationActions.Count == 0)
                break;

            liquidationActions.Add(new GameAction.DeclareBankruptcy());
            var choice = await _personas[player.Id].ChooseActionAsync(CreateView(player.Id), liquidationActions, ct);
            if (choice is GameAction.DeclareBankruptcy)
                break;

            await ApplyManagementActionAsync(player, choice, ct);
        }

        var bankruptResult = TryApplyAndLog(new LedgerCommand.DeclareBankruptcy(player.Id, creditor?.Id));
        SyncFromView(bankruptResult.State);
        foreach (var ev in bankruptResult.Events)
            await _renderer.OnEventAsync(ev, CreateView(), ct);
    }
}
