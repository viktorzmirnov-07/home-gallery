using HomeGallery.Application;
using HomeGallery.Application.Media;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HomeGallery.Infrastructure.Tagging;

public sealed record TagProgress(bool Active = false, string Scope = "", int Total = 0,
    int Done = 0, int Failed = 0, string Message = "Idle", string? LastError = null);

public sealed class TaggingService(IGalleryCatalog catalog, IMediaService media, TaggerOptions options,
    VisionClient client, ILogger<TaggingService> logger) : IHostedService
{
    private readonly object gate = new();
    private readonly CancellationTokenSource shutdown = new();
    private volatile bool stopping;
    private volatile TagProgress progress = new();
    private Task run = Task.CompletedTask;
    public TagProgress Status => progress;

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        stopping = true;
        await shutdown.CancelAsync();
        await run.WaitAsync(cancellationToken);
    }

    public void RequestStop() => stopping = true;

    public TagProgress Start(string scope, bool retag)
    {
        if (scope is not ("sfw" or "nsfw")) throw new ArgumentException("Choose SFW or NSFW tagging.");
        if (!options.Enabled) throw new InvalidOperationException("Local vision tagging is disabled for this library.");
        lock (gate)
        {
            if (!run.IsCompleted) return progress;
            stopping = false;
            progress = new(true, scope, Message: "Waiting for GPU");
            run = Task.Run(() => ProcessAsync(scope, retag, shutdown.Token));
            return progress;
        }
    }

    public async Task<bool> ReadyAsync(CancellationToken ct)
    {
        if (!options.Enabled) return false;
        using var probe = CancellationTokenSource.CreateLinkedTokenSource(ct);
        probe.CancelAfter(TimeSpan.FromMilliseconds(1500));
        try { await client.QueueAsync(probe.Token); return true; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or InvalidDataException or System.Text.Json.JsonException) { return false; }
    }

    private async Task ProcessAsync(string scope, bool retag, CancellationToken ct)
    {
        try
        {
            var items = catalog.All().Where(item => item.Scope == scope && (retag || item.Tagged == 0)).ToList();
            progress = progress with { Total = items.Count };
            foreach (var item in items)
            {
                if (stopping) break;
                using var lease = await AcquireIdleGpuAsync(ct);
                if (lease == null) break;
                progress = progress with { Message = $"Tagging {scope.ToUpperInvariant()} · {progress.Done + progress.Failed + 1} / {items.Count}" };
                try
                {
                    await client.FreeModelMemoryAsync(ct);
                    var tags = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var frame in await media.GetTagFramesAsync(item, ct))
                        tags.UnionWith(await client.ClassifyAsync(frame, scope, lease.Token, ct));
                    if (!catalog.SetClassification(item, tags)) throw new InvalidOperationException("The media changed during tagging.");
                    progress = progress with { Done = progress.Done + 1 };
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "Vision tagging failed for a library item.");
                    progress = progress with { Failed = progress.Failed + 1, LastError = ex.Message };
                }
                finally { await WaitForQueueAsync(ct); }
            }
            progress = progress with { Message = $"{(stopping ? "Stopped" : "Finished")} · {progress.Done} tagged · {progress.Failed} failed" };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { progress = progress with { Message = "Stopped" }; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Vision tagging stopped.");
            progress = progress with { Message = "Tagging stopped", LastError = ex.Message };
        }
        finally { progress = progress with { Active = false }; }
    }

    private async Task<BridgeLease?> AcquireIdleGpuAsync(CancellationToken ct)
    {
        while (!stopping)
        {
            ct.ThrowIfCancellationRequested();
            var lease = BridgeLease.TryAcquire(options.BridgeState);
            if (lease != null)
            {
                try { if (!(await client.QueueAsync(ct)).Busy) return lease; }
                catch { lease.Dispose(); throw; }
                lease.Dispose();
                progress = progress with { Message = "Paused · ComfyUI is generating" };
            }
            else progress = progress with { Message = "Paused · Bridge is using the GPU" };
            await Task.Delay(2000, ct);
        }
        return null;
    }

    private async Task WaitForQueueAsync(CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try { if (!(await client.QueueAsync(ct)).OwnJob) return; }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                stopping = true;
                progress = progress with { Message = "Waiting for ComfyUI to confirm the job has ended" };
            }
            await Task.Delay(2000, ct);
        }
    }
}
