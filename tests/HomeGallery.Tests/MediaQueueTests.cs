using HomeGallery.Infrastructure.Media;

namespace HomeGallery.Tests;

public sealed class MediaQueueTests
{
    [Fact]
    public async Task Opening_a_waiting_preview_uses_the_reserved_slot_and_survives_a_disconnected_prefetch()
    {
        var queue = new MediaWorkQueue(2, reservedForViewer: 1);
        var background = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var opened = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var viewerReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var disconnect = new CancellationTokenSource();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var first = queue.RunAsync("first", 3, () => background.Task, timeout.Token);
        var next = queue.RunAsync("second", 2, () => Task.FromResult("older thumbnail"), timeout.Token);
        int decoded = 0;
        var prefetch = queue.RunAsync("viewer", 1, async () =>
        {
            Interlocked.Increment(ref decoded);
            viewerReady.TrySetResult();
            return await opened.Task;
        }, disconnect.Token);

        var viewer = queue.RunAsync("viewer", 0, () => throw new InvalidOperationException("duplicate decode"), timeout.Token);
        await viewerReady.Task.WaitAsync(timeout.Token);
        disconnect.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => prefetch);
        Assert.False(next.IsCompleted);
        opened.SetResult("viewer preview");
        Assert.Equal("viewer preview", await viewer);
        Assert.Equal(1, decoded);
        background.SetResult("first thumbnail");
        Assert.Equal("first thumbnail", await first);
        Assert.Equal("older thumbnail", await next);
    }
}
