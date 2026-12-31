using Monopoly.Core.Engine;

namespace Monopoly.Tui;

/// <summary>
/// Offline game driver running GameEngine and bots directly in-process.
/// </summary>
public sealed class LocalGameDriver(GameEngine engine) : IGameDriver
{
    public Task RunAsync(CancellationToken ct = default) =>
        engine.RunAsync(ct: ct);
}
