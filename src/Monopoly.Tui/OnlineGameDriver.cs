namespace Monopoly.Tui;

/// <summary>
/// Online game driver implementing <see cref="IGameDriver"/> by encapsulating the
/// remote WebSocket session lifecycle behind the same <see cref="RunAsync"/> contract
/// as <see cref="LocalGameDriver"/>.
/// </summary>
public sealed class OnlineGameDriver : IGameDriver
{
    private readonly OnlineGameAdapter _adapter;
    private readonly Func<CancellationToken, Task>? _cleanupAsync;
    private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public OnlineGameDriver(
        OnlineGameAdapter adapter,
        Func<CancellationToken, Task>? cleanupAsync = null)
    {
        _adapter = adapter;
        _cleanupAsync = cleanupAsync;
    }

    public OnlineGameAdapter Adapter => _adapter;

    public void Complete() => _completed.TrySetResult();

    public async Task RunAsync(CancellationToken ct = default)
    {
        using var reg = ct.Register(() => _completed.TrySetResult());
        try
        {
            await _completed.Task.ConfigureAwait(false);
        }
        finally
        {
            if (_cleanupAsync is not null)
            {
                using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _cleanupAsync(closeCts.Token).ConfigureAwait(false);
            }
        }
    }
}
