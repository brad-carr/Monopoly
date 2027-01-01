using Monopoly.Core.Data;
using Monopoly.Tui;

namespace Monopoly.Tui.Tests;

public sealed class OnlineGameDriverTests
{
    private static OnlineGameAdapter CreateAdapter()
    {
        var uk = EditionLoader.Load("uk");
        return new OnlineGameAdapter(
            () => uk,
            (_, _, _) => { },
            (_, _, _) => { },
            (_, _, _) => { });
    }

    [Fact]
    public async Task RunAsync_CompletesOnCompleteAndRunsCleanupOnce()
    {
        var cleanupCalls = 0;
        var driver = new OnlineGameDriver(
            CreateAdapter(),
            _ =>
            {
                cleanupCalls++;
                return Task.CompletedTask;
            });

        var runTask = driver.RunAsync();
        Assert.False(runTask.IsCompleted);

        driver.Complete();
        await runTask;

        Assert.Equal(1, cleanupCalls);
    }

    [Fact]
    public async Task RunAsync_CompletesOnCancellationAndRunsCleanup()
    {
        var cleanedUp = false;
        var driver = new OnlineGameDriver(
            CreateAdapter(),
            _ =>
            {
                cleanedUp = true;
                return Task.CompletedTask;
            });

        using var cts = new CancellationTokenSource();
        var runTask = driver.RunAsync(cts.Token);
        cts.Cancel();

        await runTask;
        Assert.True(cleanedUp);
    }
}
