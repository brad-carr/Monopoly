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
    private readonly Dictionary<AccountId, IPlayerPersona> _personas = [];
    private readonly List<AccountId> _turnOrder = [];
    private readonly Custodian _custodian;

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

        var initialProps = _board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .OrderBy(t => t.Position)
            .Select(t => new PropertySnapshot(t.Position, null, 0, false))
            .ToArray();

        _custodian = new Custodian(new GameView(
            0,
            AccountId.Bank,
            _board.Tiles,
            [],
            initialProps,
            32,
            12));

        foreach (var persona in personas)
        {
            var account = _custodian.MintAccount(persona.Name, persona.Token, AccountType.Player, initialCash: 1500);
            _turnOrder.Add(account.Id);
            _personas[account.Id] = persona;
        }

        if (_turnOrder.Count < 2)
        {
            throw new ArgumentException("Monopoly requires at least 2 players.", nameof(personas));
        }
        if (_turnOrder.Count > 5)
        {
            throw new ArgumentException("Monopoly supports at most 5 players.", nameof(personas));
        }

        _custodian.MintAccount("Free Parking", "Pot", AccountType.FreeParking);
        _custodian.AdvanceTurn(0, _turnOrder[0]);
    }

    public GameView CreateView() => _custodian.Current;

    private GameView CreateView(AccountId actorId) => _custodian.Current with { CurrentPlayerId = actorId };

    private AccountSnapshot Player(AccountId id) => _custodian.Current.GetPlayer(id);

    private PropertySnapshot Property(int pos) => _custodian.Current.GetProperty(pos);

    public async Task<AccountId> RunAsync(int? maxTurns = null, CancellationToken ct = default)
    {
        await _renderer.OnEventAsync(new GameEvent.GameStarted(_custodian.Current.Players.Where(p => p.Type == AccountType.Player).ToArray()), CreateView(), ct);

        var currentIndex = 0;
        while (maxTurns is null || _custodian.Current.TurnNumber < maxTurns)
        {
            var activePlayers = _custodian.Current.ActiveParticipants;
            if (activePlayers.Count == 1)
            {
                await _renderer.OnEventAsync(new GameEvent.GameEnded(activePlayers[0].AccountId, _custodian.Current.TurnNumber), CreateView(), ct);
                return activePlayers[0].AccountId;
            }

            var playerId = _turnOrder[currentIndex];
            if (!Player(playerId).IsBankrupt)
            {
                _custodian.AdvanceTurn(_custodian.Current.TurnNumber + 1, playerId);
                await PlayTurnAsync(playerId, ct);
            }

            currentIndex = (currentIndex + 1) % _turnOrder.Count;
        }

        var winner = _custodian.Current.ActiveParticipants.MaxBy(p => Player(p.AccountId).Cash)!;
        await _renderer.OnEventAsync(new GameEvent.GameEnded(winner.AccountId, _custodian.Current.TurnNumber), CreateView(), ct);
        return winner.AccountId;
    }

    private async Task PlayTurnAsync(AccountId playerId, CancellationToken ct)
    {
        await _renderer.OnEventAsync(new GameEvent.TurnStarted(_custodian.Current.TurnNumber, playerId), CreateView(), ct);

        await ManagePropertiesAsync(playerId, ct);

        var consecutiveDoubles = 0;
        while (!Player(playerId).IsBankrupt)
        {
            if (Player(playerId).InJail)
            {
                var released = await HandleJailTurnAsync(playerId, ct);
                if (!released)
                {
                    return;
                }
            }

            var roll = _dice.Roll();
            await _renderer.OnEventAsync(new GameEvent.DiceRolled(playerId, roll.Die1, roll.Die2, roll.IsDouble), CreateView(), ct);

            if (roll.IsDouble)
            {
                consecutiveDoubles++;
                if (consecutiveDoubles == 3)
                {
                    await SendToJailAsync(playerId, ct);
                    return;
                }
            }

            await MovePlayerAsync(playerId, roll.Total, roll.Total, ct);

            var after = Player(playerId);
            if (!roll.IsDouble || after.InJail || after.IsBankrupt)
            {
                return;
            }
        }
    }

    private async Task<bool> HandleJailTurnAsync(AccountId playerId, CancellationToken ct)
    {
        var player = Player(playerId);
        var actions = new List<GameAction> { new GameAction.RollForJailDouble() };
        if (player.HoldsGetOutOfJailCard)
        {
            actions.Add(new GameAction.UseGetOutOfJailFreeCard());
        }
        if (player.Cash >= JailFine)
        {
            actions.Add(new GameAction.PayJailFine());
        }

        var choice = await _personas[playerId].ChooseActionAsync(CreateView(), actions, ct);
        switch (choice)
        {
            case GameAction.UseGetOutOfJailFreeCard when Player(playerId).Cards.Any(c => c.Effect == CardEffect.GetOutOfJailFree):
                var jailCard = Player(playerId).Cards.First(c => c.Effect == CardEffect.GetOutOfJailFree);
                TryApplyAndLog(new LedgerCommand.TransferCard(playerId, AccountId.Bank, jailCard));
                (jailCard.Deck == DeckType.Chance ? _chanceDeck : _communityChestDeck).ReturnToBottom(jailCard);
                _custodian.ReleaseFromJail(playerId);
                await _renderer.OnEventAsync(new GameEvent.ReleasedFromJail(playerId, "Used Get Out of Jail Free card"), CreateView(), ct);
                return true;

            case GameAction.PayJailFine when Player(playerId).Cash >= JailFine:
                TryApplyAndLog(new LedgerCommand.TransferCash(playerId, null, JailFine, "Jail fine"));
                _custodian.ReleaseFromJail(playerId);
                await _renderer.OnEventAsync(new GameEvent.ReleasedFromJail(playerId, $"Paid {JailFine} fine"), CreateView(), ct);
                return true;

            default:
                var roll = _dice.Roll();
                await _renderer.OnEventAsync(new GameEvent.DiceRolled(playerId, roll.Die1, roll.Die2, roll.IsDouble), CreateView(), ct);
                if (roll.IsDouble)
                {
                    _custodian.ReleaseFromJail(playerId);
                    await _renderer.OnEventAsync(new GameEvent.ReleasedFromJail(playerId, "Rolled a double"), CreateView(), ct);
                    await MovePlayerAsync(playerId, roll.Total, roll.Total, ct);
                    return false;
                }

                _custodian.IncrementJailTurn(playerId);
                if (Player(playerId).JailTurns >= MaxJailTurns)
                {
                    await ChargePlayerAsync(playerId, JailFine, null, ct);
                    if (!Player(playerId).IsBankrupt)
                    {
                        _custodian.ReleaseFromJail(playerId);
                        await _renderer.OnEventAsync(new GameEvent.ReleasedFromJail(playerId, $"Paid {JailFine} after 3 turns"), CreateView(), ct);
                        await MovePlayerAsync(playerId, roll.Total, roll.Total, ct);
                    }
                }
                return false;
        }
    }

    private async Task MovePlayerAsync(AccountId playerId, int steps, int lastDiceTotal, CancellationToken ct)
    {
        var from = Player(playerId).Position;
        var raw = from + steps;
        var passedGo = steps > 0 && raw >= Board.TileCount;
        var to = ((raw % Board.TileCount) + Board.TileCount) % Board.TileCount;
        _custodian.MovePlayer(playerId, to);

        if (passedGo)
        {
            TryApplyAndLog(new LedgerCommand.TransferCash(AccountId.Bank, playerId, GoSalary, "Passed Go"));
        }

        await _renderer.OnEventAsync(new GameEvent.PlayerMoved(playerId, from, to, passedGo), CreateView(), ct);
        await ResolveLandingAsync(playerId, _board.GetTile(to), lastDiceTotal, ct);
    }

    private async Task MovePlayerToAsync(AccountId playerId, int targetPosition, bool collectGo, int lastDiceTotal, CancellationToken ct)
    {
        var from = Player(playerId).Position;
        var passedGo = collectGo && targetPosition < from;
        _custodian.MovePlayer(playerId, targetPosition);

        if (passedGo || (collectGo && targetPosition == Board.GoPosition && from != Board.GoPosition))
        {
            TryApplyAndLog(new LedgerCommand.TransferCash(AccountId.Bank, playerId, GoSalary, "Passed Go"));
            passedGo = true;
        }

        await _renderer.OnEventAsync(new GameEvent.PlayerMoved(playerId, from, targetPosition, passedGo), CreateView(), ct);
        await ResolveLandingAsync(playerId, _board.GetTile(targetPosition), lastDiceTotal, ct);
    }

    private async Task ResolveLandingAsync(AccountId playerId, Tile tile, int lastDiceTotal, CancellationToken ct)
    {
        switch (tile.Type)
        {
            case TileType.Property or TileType.Station or TileType.Utility:
                await ResolveOwnableTileAsync(playerId, tile, lastDiceTotal, ct);
                break;

            case TileType.Tax:
                var taxAmount = tile.TaxAmount;
                if (_rules.ClassicTenPercentIncomeTax && tile.Id == "income_tax")
                {
                    var player = Player(playerId);
                    var worth = player.Cash + player.OwnedPositions.Sum(pos =>
                        _board.GetTile(pos).Price + (Property(pos).Houses * _board.GetTile(pos).HouseCost));
                    var percentAmount = (int)Math.Ceiling(worth * 0.10);
                    var taxChoice = await _personas[playerId].ChooseActionAsync(
                        CreateView(),
                        [new GameAction.PayIncomeTaxFlat(tile.TaxAmount), new GameAction.PayIncomeTaxPercent(percentAmount)],
                        ct);
                    taxAmount = taxChoice is GameAction.PayIncomeTaxPercent p ? p.Amount : tile.TaxAmount;
                }
                await _renderer.OnEventAsync(new GameEvent.TaxPaid(playerId, tile.Position, tile.Name, taxAmount), CreateView(), ct);
                await ChargePlayerAsync(playerId, taxAmount, _rules.FreeParkingPot ? AccountId.FreeParking : null, ct);
                break;

            case TileType.FreeParking:
                if (_rules.FreeParkingPot && Player(AccountId.FreeParking).Cash > 0)
                {
                    var pot = Player(AccountId.FreeParking).Cash;
                    TryApplyAndLog(new LedgerCommand.TransferCash(AccountId.FreeParking, playerId, pot, "Free Parking pot"));
                    await _renderer.OnEventAsync(new GameEvent.FreeParkingCollected(playerId, pot), CreateView(), ct);
                }
                break;

            case TileType.Chance:
                await DrawAndApplyCardAsync(playerId, _chanceDeck, lastDiceTotal, ct);
                break;

            case TileType.CommunityChest:
                await DrawAndApplyCardAsync(playerId, _communityChestDeck, lastDiceTotal, ct);
                break;

            case TileType.Go:
                if (_rules.DoubleGoOnLanding)
                {
                    TryApplyAndLog(new LedgerCommand.TransferCash(AccountId.Bank, playerId, _rules.GoSalary, "Double GO bonus"));
                }
                break;

            case TileType.GoToJail:
                await SendToJailAsync(playerId, ct);
                break;
        }
    }

    private async Task ResolveOwnableTileAsync(AccountId playerId, Tile tile, int lastDiceTotal, CancellationToken ct)
    {
        var property = Property(tile.Position);
        if (property.OwnerId is null)
        {
            var actions = new List<GameAction> { new GameAction.DeclineProperty(tile.Position) };
            if (Player(playerId).Cash >= tile.Price)
            {
                actions.Insert(0, new GameAction.BuyProperty(tile.Position));
            }

            var choice = await _personas[playerId].ChooseActionAsync(CreateView(), actions, ct);
            if (choice is GameAction.BuyProperty && Player(playerId).Cash >= tile.Price)
            {
                TryApplyAndLog(new LedgerCommand.TransferProperty(tile.Position, AccountId.Bank, playerId, tile.Price));
                await _renderer.OnEventAsync(new GameEvent.PropertyPurchased(playerId, tile.Position, tile.Name, tile.Price), CreateView(), ct);
            }
            else
            {
                await _renderer.OnEventAsync(new GameEvent.PropertyDeclined(playerId, tile.Position, tile.Name), CreateView(), ct);
                if (_rules.AuctionOnDecline)
                {
                    await RunAuctionAsync(tile, ct);
                }
            }
            return;
        }

        if (property.OwnerId == playerId || property.IsMortgaged)
        {
            return;
        }

        var owner = Player(property.OwnerId.Value);
        var rent = CalculateRent(tile, property, owner, lastDiceTotal);
        await _renderer.OnEventAsync(new GameEvent.RentPaid(playerId, owner.Id, tile.Position, tile.Name, rent), CreateView(), ct);
        await ChargePlayerAsync(playerId, rent, owner.Id, ct);
    }

    private int CalculateRent(Tile tile, PropertySnapshot property, AccountSnapshot owner, int lastDiceTotal) =>
        tile.Type switch
        {
            TileType.Station => tile.Rent![Math.Clamp(CountOwnedOfType(owner, TileType.Station) - 1, 0, 3)],
            TileType.Utility => CountOwnedOfType(owner, TileType.Utility) >= 2 ? lastDiceTotal * 10 : lastDiceTotal * 4,
            TileType.Property when property.Houses > 0 => tile.Rent![Math.Clamp(property.Houses, 1, 5)],
            TileType.Property => HasColorMonopoly(owner, tile.ColorGroup) ? tile.Rent![0] * 2 : tile.Rent![0],
            _ => 0
        };

    private int CountOwnedOfType(AccountSnapshot owner, TileType type) =>
        owner.OwnedPositions.Count(pos => _board.GetTile(pos).Type == type);

    private bool HasColorMonopoly(AccountSnapshot owner, ColorGroup group) =>
        group != ColorGroup.None &&
        _board.GetColorGroup(group).All(t => Property(t.Position).OwnerId == owner.Id);

    private async Task DrawAndApplyCardAsync(AccountId playerId, Deck deck, int lastDiceTotal, CancellationToken ct)
    {
        var card = deck.Draw();
        await _renderer.OnEventAsync(new GameEvent.CardDrawn(playerId, deck.Type, card.Text), CreateView(), ct);

        switch (card.Effect)
        {
            case CardEffect.MoveTo when card.TargetPosition is int target:
                await MovePlayerToAsync(playerId, target, collectGo: true, lastDiceTotal, ct);
                break;

            case CardEffect.MoveRelative:
                await MovePlayerAsync(playerId, card.Amount, lastDiceTotal, ct);
                break;

            case CardEffect.GoToJail:
                await SendToJailAsync(playerId, ct);
                break;

            case CardEffect.GetOutOfJailFree:
                TryApplyAndLog(new LedgerCommand.TransferCard(AccountId.Bank, playerId, card));
                break;

            case CardEffect.Receive:
                TryApplyAndLog(new LedgerCommand.TransferCash(AccountId.Bank, playerId, card.Amount, card.Text));
                break;

            case CardEffect.Pay:
                await ChargePlayerAsync(playerId, card.Amount, null, ct);
                break;

            case CardEffect.ReceiveFromEachPlayer:
                foreach (var otherId in _custodian.Current.ActiveParticipants.Where(p => p.AccountId != playerId).Select(p => p.AccountId).ToArray())
                {
                    await ChargePlayerAsync(otherId, card.Amount, playerId, ct);
                }
                break;

            case CardEffect.PayEachPlayer:
                foreach (var otherId in _custodian.Current.ActiveParticipants.Where(p => p.AccountId != playerId).Select(p => p.AccountId).ToArray())
                {
                    if (Player(playerId).IsBankrupt) break;
                    await ChargePlayerAsync(playerId, card.Amount, otherId, ct);
                }
                break;

            case CardEffect.Repairs:
                var player = Player(playerId);
                var houses = player.OwnedPositions.Sum(pos => Property(pos).Houses is > 0 and < 5 ? Property(pos).Houses : 0);
                var hotels = player.OwnedPositions.Count(pos => Property(pos).Houses == 5);
                var total = (houses * card.PerHouse) + (hotels * card.PerHotel);
                if (total > 0)
                {
                    await ChargePlayerAsync(playerId, total, null, ct);
                }
                break;
        }
    }

    private async Task SendToJailAsync(AccountId playerId, CancellationToken ct)
    {
        _custodian.SendToJail(playerId);
        await _renderer.OnEventAsync(new GameEvent.SentToJail(playerId), CreateView(), ct);
    }

    private static int UnmortgageCost(Tile tile) => (int)Math.Ceiling(tile.MortgageValue * 1.1);

    private bool CanBuildHouse(AccountId playerId, int position)
    {
        var tile = _board.GetTile(position);
        if (tile.Type != TileType.Property || tile.ColorGroup == ColorGroup.None)
            return false;

        var prop = Property(position);
        var player = Player(playerId);
        if (prop.OwnerId != playerId || prop.IsMortgaged || prop.Houses >= 5)
            return false;

        if (player.Cash < tile.HouseCost)
            return false;

        if (!HasColorMonopoly(player, tile.ColorGroup))
            return false;

        var groupTiles = _board.GetColorGroup(tile.ColorGroup);
        if (groupTiles.Any(t => Property(t.Position).IsMortgaged))
            return false;

        var minHouses = groupTiles.Min(t => Property(t.Position).Houses);
        if (prop.Houses > minHouses)
            return false;

        return prop.Houses == 4 ? _custodian.Current.AvailableHotels > 0 : _custodian.Current.AvailableHouses > 0;
    }

    private bool CanSellHouse(AccountId playerId, int position)
    {
        var tile = _board.GetTile(position);
        if (tile.Type != TileType.Property || tile.ColorGroup == ColorGroup.None)
            return false;

        var prop = Property(position);
        if (prop.OwnerId != playerId || prop.Houses <= 0)
            return false;

        if (prop.Houses == 5 && _custodian.Current.AvailableHouses < 4)
            return false;

        var maxHouses = _board.GetColorGroup(tile.ColorGroup).Max(t => Property(t.Position).Houses);
        return prop.Houses == maxHouses;
    }

    private bool CanMortgage(AccountId playerId, int position)
    {
        var tile = _board.GetTile(position);
        var prop = Property(position);
        if (prop.OwnerId != playerId || prop.IsMortgaged || prop.Houses > 0)
            return false;

        if (tile.Type == TileType.Property && tile.ColorGroup != ColorGroup.None)
        {
            if (_board.GetColorGroup(tile.ColorGroup).Any(t => Property(t.Position).Houses > 0))
                return false;
        }

        return true;
    }

    private bool CanUnmortgage(AccountId playerId, int position)
    {
        var tile = _board.GetTile(position);
        var prop = Property(position);
        return prop.OwnerId == playerId && prop.IsMortgaged && Player(playerId).Cash >= UnmortgageCost(tile);
    }

    private async Task ManagePropertiesAsync(AccountId playerId, CancellationToken ct)
    {
        while (!Player(playerId).IsBankrupt)
        {
            var actions = new List<GameAction>();
            foreach (var pos in Player(playerId).OwnedPositions.OrderBy(p => p))
            {
                if (CanBuildHouse(playerId, pos))
                    actions.Add(new GameAction.BuildHouse(pos));
                if (CanUnmortgage(playerId, pos))
                    actions.Add(new GameAction.UnmortgageProperty(pos));
                if (CanSellHouse(playerId, pos))
                    actions.Add(new GameAction.SellHouse(pos));
                if (CanMortgage(playerId, pos))
                    actions.Add(new GameAction.MortgageProperty(pos));
            }

            if (actions.Count == 0 && !CanProposeAnyTrade(playerId))
                return;

            actions.Add(new GameAction.EndTurnManagement());
            actions.Add(new GameAction.DeclareBankruptcy());
            var choice = await _personas[playerId].ChooseActionAsync(CreateView(), actions, ct);
            if (choice is GameAction.EndTurnManagement)
                return;

            if (choice is GameAction.DeclareBankruptcy)
            {
                await BankruptPlayerAsync(playerId, null, ct);
                return;
            }

            await ApplyManagementActionAsync(playerId, choice, ct);
        }
    }

    private async Task RunAuctionAsync(Tile tile, CancellationToken ct)
    {
        var stillIn = _custodian.Current.ActiveParticipants.Select(p => p.AccountId).ToList();
        if (stillIn.Count == 0)
        {
            return;
        }

        await _renderer.OnEventAsync(new GameEvent.AuctionStarted(tile.Position, tile.Name), CreateView(), ct);

        var currentBid = 0;
        AccountId? highestBidderId = null;
        var idx = 0;

        while (stillIn.Count > 1 || (stillIn.Count == 1 && highestBidderId is null))
        {
            var bidderId = stillIn[idx % stillIn.Count];
            var nextBid = currentBid + _rules.AuctionMinIncrement;
            var actions = new List<GameAction> { new GameAction.PassAuction(tile.Position) };
            if (Player(bidderId).Cash >= nextBid)
            {
                actions.Insert(0, new GameAction.PlaceBid(tile.Position, nextBid, currentBid, highestBidderId));
            }

            var choice = await _personas[bidderId].ChooseActionAsync(CreateView(bidderId), actions, ct);
            if (choice is GameAction.PlaceBid bid && Player(bidderId).Cash >= bid.Amount && bid.Amount > currentBid)
            {
                currentBid = bid.Amount;
                highestBidderId = bidderId;
                await _renderer.OnEventAsync(new GameEvent.BidPlaced(bidderId, tile.Position, currentBid), CreateView(), ct);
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

        if (highestBidderId is AccountId winnerId)
        {
            TryApplyAndLog(new LedgerCommand.TransferProperty(tile.Position, AccountId.Bank, winnerId, currentBid));
            await _renderer.OnEventAsync(new GameEvent.AuctionWon(winnerId, tile.Position, tile.Name, currentBid), CreateView(), ct);
        }
        else
        {
            await _renderer.OnEventAsync(new GameEvent.AuctionNoSale(tile.Position, tile.Name), CreateView(), ct);
        }
    }

    public async Task<bool> ProposeTradeAsync(
        AccountId fromPlayerId,
        GameAction.ProposeTrade trade,
        CancellationToken ct = default)
    {
        var from = _custodian.Current.Players.FirstOrDefault(p => p.Id == fromPlayerId && !p.IsBankrupt);
        var to = _custodian.Current.Players.FirstOrDefault(p => p.Id == trade.TargetPlayerId && !p.IsBankrupt);
        if (from is null || to is null || from.Id == to.Id || from.Type != AccountType.Player || to.Type != AccountType.Player)
            return false;

        if (trade.OfferedCash < 0 || trade.RequestedCash < 0)
            return false;

        var hasOffer = trade.OfferedCash > 0 || trade.OfferedPositions.Count > 0;
        var hasRequest = trade.RequestedCash > 0 || trade.RequestedPositions.Count > 0;
        if (!hasOffer || !hasRequest)
            return false;

        if (from.Cash < trade.OfferedCash || to.Cash < trade.RequestedCash)
            return false;

        bool HasBuildingsInColorGroup(int pos)
        {
            var group = _board.GetTile(pos).ColorGroup;
            return group != ColorGroup.None &&
                _board.Tiles.Where(t => t.ColorGroup == group).Any(t => Property(t.Position).Houses > 0);
        }

        if (trade.OfferedPositions.Any(pos => Property(pos).OwnerId != from.Id || HasBuildingsInColorGroup(pos)))
            return false;

        if (trade.RequestedPositions.Any(pos => Property(pos).OwnerId != to.Id || HasBuildingsInColorGroup(pos)))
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
            TryApplyAndLog(new LedgerCommand.TransferCash(from.Id, to.Id, netCash, "Trade cash"));
        }
        else if (netCash < 0)
        {
            TryApplyAndLog(new LedgerCommand.TransferCash(to.Id, from.Id, -netCash, "Trade cash"));
        }

        foreach (var pos in trade.OfferedPositions.Distinct())
        {
            TryApplyAndLog(new LedgerCommand.TransferProperty(pos, from.Id, to.Id, 0));
        }

        foreach (var pos in trade.RequestedPositions.Distinct())
        {
            TryApplyAndLog(new LedgerCommand.TransferProperty(pos, to.Id, from.Id, 0));
        }

        await _renderer.OnEventAsync(new GameEvent.TradeAccepted(
            from.Id, to.Id, trade.OfferedCash, trade.RequestedCash, trade.OfferedPositions, trade.RequestedPositions), CreateView(), ct);
        return true;
    }

    private bool CanProposeAnyTrade(AccountId playerId) =>
        _custodian.Current.Players.Any(p => p.Id != playerId && !p.IsBankrupt &&
            (p.OwnedPositions.Any(pos => Property(pos).Houses == 0) || Player(playerId).OwnedPositions.Any(pos => Property(pos).Houses == 0)));

    private async Task ApplyManagementActionAsync(AccountId playerId, GameAction action, CancellationToken ct)
    {
        switch (action)
        {
            case GameAction.ProposeTrade trade:
                await ProposeTradeAsync(playerId, trade, ct);
                break;

            case GameAction.BuildHouse b when CanBuildHouse(playerId, b.Position):
            {
                var result = TryApplyAndLog(new LedgerCommand.BuildHouse(playerId, b.Position));
                foreach (var ev in result.Events)
                    await _renderer.OnEventAsync(ev, CreateView(), ct);
                break;
            }

            case GameAction.SellHouse s when CanSellHouse(playerId, s.Position):
            {
                var result = TryApplyAndLog(new LedgerCommand.SellHouse(playerId, s.Position));
                foreach (var ev in result.Events)
                    await _renderer.OnEventAsync(ev, CreateView(), ct);
                break;
            }

            case GameAction.MortgageProperty m when CanMortgage(playerId, m.Position):
            {
                var result = TryApplyAndLog(new LedgerCommand.MortgageProperty(playerId, m.Position));
                foreach (var ev in result.Events)
                    await _renderer.OnEventAsync(ev, CreateView(), ct);
                break;
            }

            case GameAction.UnmortgageProperty u when CanUnmortgage(playerId, u.Position):
            {
                var result = TryApplyAndLog(new LedgerCommand.UnmortgageProperty(playerId, u.Position));
                if (result.Succeeded)
                {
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
            var entry = GameEventLog.Deserialize(GameEventLog.SerializeLedger(_custodian.Current.TurnNumber, command));
            _logWriter.Write(entry);
        }
        return result;
    }

    private async Task<int> ChargePlayerAsync(AccountId playerId, int amount, AccountId? creditorId, CancellationToken ct)
    {
        // Mediator loop: attempt TransferCash on the ledger; if Shortfall > 0, let the player raise funds
        while (true)
        {
            var attempt = TryApplyAndLog(new LedgerCommand.TransferCash(playerId, creditorId, amount));
            if (attempt.Succeeded)
            {
                return amount;
            }

            var liquidationActions = new List<GameAction>();
            foreach (var pos in Player(playerId).OwnedPositions.OrderBy(p => p))
            {
                if (CanSellHouse(playerId, pos))
                    liquidationActions.Add(new GameAction.SellHouse(pos));
                if (CanMortgage(playerId, pos))
                    liquidationActions.Add(new GameAction.MortgageProperty(pos));
            }

            if (liquidationActions.Count == 0)
                break;

            liquidationActions.Add(new GameAction.DeclareBankruptcy(Math.Max(0, amount - Player(playerId).Cash)));
            var choice = await _personas[playerId].ChooseActionAsync(CreateView(playerId), liquidationActions, ct);
            if (choice is GameAction.DeclareBankruptcy)
                break;

            await ApplyManagementActionAsync(playerId, choice, ct);
        }

        var actualCollected = Math.Min(amount, Math.Max(0, Player(playerId).Cash));
        await BankruptPlayerAsync(playerId, creditorId, ct);
        return actualCollected;
    }

    private async Task BankruptPlayerAsync(AccountId playerId, AccountId? creditorId, CancellationToken ct)
    {
        var heldCards = creditorId is null ? Player(playerId).Cards.ToArray() : [];
        var bankruptResult = TryApplyAndLog(new LedgerCommand.DeclareBankruptcy(playerId, creditorId));
        foreach (var card in heldCards)
        {
            (card.Deck == DeckType.Chance ? _chanceDeck : _communityChestDeck).ReturnToBottom(card);
        }
        foreach (var ev in bankruptResult.Events)
            await _renderer.OnEventAsync(ev, CreateView(), ct);
    }
}
