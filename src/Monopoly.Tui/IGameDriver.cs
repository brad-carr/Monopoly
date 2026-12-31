namespace Monopoly.Tui;

/// <summary>
/// Abstraction decoupling the TUI from how a Monopoly game is hosted
/// (offline local engine vs. remote WebSocket server via Monopoly.Client).
/// </summary>
public interface IGameDriver
{
    /// <summary>
    /// Starts and runs the game session until completion or cancellation.
    /// </summary>
    Task RunAsync(CancellationToken ct = default);
}
