using Monopoly.Core.Model;

namespace Monopoly.Core.Engine;

/// <summary>
/// Sole guardian of live game state. Holds the immutable <see cref="GameView"/>
/// privately so no other actor can mutate cash, title deeds, buildings, or cards.
/// </summary>
internal sealed class Custodian
{
    private GameView _state;

    public Custodian(GameView initialState)
    {
        _state = initialState ?? throw new ArgumentNullException(nameof(initialState));
    }

    /// <summary>
    /// Read-only immutable snapshot of the current game state.
    /// </summary>
    public GameView Current => _state;

    /// <summary>
    /// The sole write path for asset mutations (cash, deeds, houses, hotels, cards, mortgages, bankruptcy).
    /// Delegates invariant checks to <see cref="GameLedger.TryApply"/>.
    /// </summary>
    public ApplyResult TryApply(LedgerCommand command)
    {
        var result = GameLedger.TryApply(_state, command);
        if (result.Succeeded)
        {
            _state = result.State;
        }
        return result;
    }

    /// <summary>
    /// Mints a new unique <see cref="AccountId"/> and registers its account with the Custodian.
    /// Players enter the game account-less and receive a minted account upon joining.
    /// </summary>
    public AccountSnapshot MintAccount(string name, string token, AccountType type = AccountType.Player, int initialCash = 0)
    {
        var id = type switch
        {
            AccountType.Bank => AccountId.Bank,
            AccountType.FreeParking => AccountId.FreeParking,
            _ => AccountId.New()
        };
        var position = type == AccountType.Player ? 0 : -1;
        var account = new AccountSnapshot(id, name, token, initialCash, position, false, 0, 0, false, [], [], type);
        _state = _state with { Players = [.. _state.Players, account] };
        return account;
    }

    public void AdvanceTurn(int turnNumber, AccountId currentPlayerId) =>
        _state = _state with { TurnNumber = turnNumber, CurrentPlayerId = currentPlayerId };

    public void MovePlayer(AccountId playerId, int newPosition) =>
        UpdatePlayer(playerId, p => p with { Position = newPosition });

    public void SendToJail(AccountId playerId) =>
        UpdatePlayer(playerId, p => p with { Position = Board.JailPosition, InJail = true, JailTurns = 0 });

    public void ReleaseFromJail(AccountId playerId) =>
        UpdatePlayer(playerId, p => p with { InJail = false, JailTurns = 0 });

    public void IncrementJailTurn(AccountId playerId) =>
        UpdatePlayer(playerId, p => p with { JailTurns = p.JailTurns + 1 });

    private void UpdatePlayer(AccountId playerId, Func<AccountSnapshot, AccountSnapshot> update) =>
        _state = _state with
        {
            Players = _state.Players.Select(p => p.Id == playerId ? update(p) : p).ToArray()
        };
}
