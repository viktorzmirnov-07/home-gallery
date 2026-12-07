using System.Text.Json;
using HomeGallery.Application;
using HomeGallery.Application.Media;
using HomeGallery.Domain;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HomeGallery.Infrastructure.Media;

public static class MediaRegistration
{
    public static IServiceCollection AddGalleryMedia(this IServiceCollection services)
    {
        services.AddSingleton<MediaCodecs>();
        services.AddSingleton<MediaCache>();
        services.AddSingleton<GalleryMediaService>();
        services.AddSingleton<IMediaService>(p => p.GetRequiredService<GalleryMediaService>());
        services.AddHostedService(p => p.GetRequiredService<GalleryMediaService>());
        return services;
    }
}

internal sealed class GalleryMediaService(IGalleryCatalog catalog, GalleryPaths paths, MediaCache cache,
    MediaCodecs codecs, IConfiguration configuration, ILogger<GalleryMediaService> logger) : BackgroundService, IMediaService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string stateFile = Path.Combine(paths.State, "video-preparation.json");
    private readonly object gate = new();
    private readonly SemaphoreSlim batchRequested = new(0, 1);
    private VideoPreparation video = new();
    private bool stopBatch;
    private bool warming;
    private string warmPhase = "Checking cached previews";
    private int warmDone;
    private int warmFailed;

    public Task<MediaResponse> OpenAsync(string id, string mode, bool prefetch, CancellationToken cancellationToken, bool publicOnly = false)
        => cache.OpenAsync(id, mode, prefetch, cancellationToken, publicOnly);

    public Task<string> GetThumbnailAsync(MediaItem item, CancellationToken cancellationToken)
        => cache.PreviewAsync(item, 480, 2, cancellationToken);

    public Task<IReadOnlyList<byte[]>> GetTagFramesAsync(MediaItem item, CancellationToken cancellationToken)
        => cache.GetTagFramesAsync(item, cancellationToken);

    public Task<MediaStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (thumbs, photos) = cache.CountPreviews();
        lock (gate)
            return Task.FromResult(new MediaStatus(new(warming, warmPhase, warmDone, warmFailed, thumbs, photos), video));
    }

    public VideoPreparation StartVideoPreparation(string scope)
    {
        if (scope == "comics" || !catalog.GetSections().Any(section => section.Id == scope)) throw new ArgumentException("Choose a media section.");
        lock (gate)
        {
            if (video.Active) return video;
            video = new(Active: true, Scope: scope, Phase: "Checking videos");
            stopBatch = false;
            SaveVideo();
            batchRequested.Release();
            return video;
        }
    }

    public void StopVideoPreparation()
    {
        lock (gate)
        {
            if (!video.Active) return;
            stopBatch = true;
            video = video with { Phase = "Stopping after current video" };
            SaveVideo();
        }
    }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        if (File.Exists(stateFile))
        {
            try
            {
                var saved = JsonSerializer.Deserialize<VideoPreparation>(File.ReadAllText(stateFile), Json);
                if (saved != null && saved.Scope != "comics" && catalog.GetSections().Any(section => section.Id == saved.Scope))
                {
                    if (saved.Active && saved.Phase != "Stopping after current video") StartVideoPreparation(saved.Scope);
                    else video = saved.Active ? saved with { Active = false, Phase = "Stopped" } : saved;
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                logger.LogWarning(ex, "Could not read video preparation state.");
            }
        }
        return base.StartAsync(cancellationToken);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
        => Task.WhenAll(IndexDurationsAsync(stoppingToken), WarmPreviewsAsync(stoppingToken), VideoBatchesAsync(stoppingToken));

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        try { await cache.DrainAsync().WaitAsync(cancellationToken); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { logger.LogDebug(ex, "Media processing ended during shutdown."); }
    }

    private async Task IndexDurationsAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                foreach (var row in catalog.All().Where(r => r.Kind == "video" && r.Duration == null))
                {
                    try { catalog.SetDuration(row, (await codecs.ProbeAsync(catalog.GetPath(row), token)).Duration); }
                    catch (FileNotFoundException ex) when (ex.InnerException is System.ComponentModel.Win32Exception)
                    {
                        logger.LogWarning("Duration indexing is waiting for FFprobe.");
                        break;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogDebug(ex, "Duration unavailable for {MediaId}.", row.Id);
                        catalog.SetDuration(row, 0);
                    }
                    await Task.Delay(50, token);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Duration indexing will retry."); }
            await Task.Delay(TimeSpan.FromSeconds(30), token);
        }
    }

    private async Task WarmPreviewsAsync(CancellationToken token)
    {
        await Task.Delay(TimeSpan.FromSeconds(3), token);
        bool enabled = configuration.GetValue("Gallery:WarmPreviews", true);
        lock (gate) warming = enabled;
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var rows = catalog.All();
                    cache.RefreshInventory(rows);
                    if (enabled)
                    {
                        foreach (var width in new[] { 480, 1920 })
                        {
                            foreach (var row in rows)
                            {
                                if ((width == 1920 && row.Kind != "image") || !cache.NeedsPreview(row, width)) continue;
                                while (cache.RecentlyOpened)
                                {
                                    lock (gate) warmPhase = "Paused while browsing";
                                    await Task.Delay(500, token);
                                }
                                lock (gate) warmPhase = width == 480 ? "Generating thumbnails" : "Generating photo previews";
                                try
                                {
                                    await cache.PreviewAsync(row, width, 3, token);
                                    lock (gate) warmDone++;
                                }
                                catch (Exception ex) when (ex is not OperationCanceledException)
                                {
                                    logger.LogDebug(ex, "Preview unavailable for {MediaId}.", row.Id);
                                    lock (gate) warmFailed++;
                                }
                                await Task.Delay(100, token);
                            }
                        }
                    }
                    var (thumbnails, photos) = cache.CountPreviews();
                    lock (gate) warmPhase = !enabled ? "On demand" : thumbnails.Remaining + photos.Remaining == 0
                        ? "Ready" : "Waiting to retry unavailable previews";
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Preview inventory will retry."); }
                await Task.Delay(TimeSpan.FromSeconds(60), token);
            }
        }
        finally { lock (gate) warming = false; }
    }

    private async Task VideoBatchesAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            await batchRequested.WaitAsync(token);
            try
            {
                string scope;
                lock (gate) scope = video.Scope;
                var rows = catalog.All().Where(r => r.Kind == "video" && r.Scope == scope).ToList();
                lock (gate) video = video with { Total = rows.Count };
                foreach (var row in rows)
                {
                    while (cache.RecentlyOpened && !ShouldStop())
                    {
                        lock (gate) video = video with { Phase = "Paused while browsing" };
                        await Task.Delay(500, token);
                    }
                    if (ShouldStop()) break;
                    token.ThrowIfCancellationRequested();
                    lock (gate) video = video with { Current = row.Name, Percent = 0, Phase = "Preparing video" };
                    try
                    {
                        bool direct = await PrepareIfNeededAsync(row, token);
                        lock (gate) video = direct ? video with { Direct = video.Direct + 1 } : video with { Converted = video.Converted + 1 };
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        lock (gate)
                        {
                            video = video with { Failed = video.Failed + 1, LastError = ex.Message };
                            if (ex is PlaybackStorageException) stopBatch = true;
                        }
                    }
                    lock (gate)
                    {
                        video = video with { Done = video.Done + 1, Percent = 100 };
                        SaveVideo();
                    }
                    await Task.Delay(200, token);
                }
                lock (gate)
                {
                    video = video with { Phase = stopBatch ? "Stopped" : "Finished", Active = false, Current = null };
                    SaveVideo();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Video preparation stopped.");
                lock (gate)
                {
                    video = video with { Phase = "Failed", Active = false, Current = null, LastError = ex.Message };
                    SaveVideo();
                }
            }
        }
    }

    private bool ShouldStop() { lock (gate) return stopBatch; }

    private async Task<bool> PrepareIfNeededAsync(MediaItem row, CancellationToken token)
    {
        if (File.Exists(cache.PlaybackPath(row))) return true;
        var path = catalog.GetPath(row);
        var info = await codecs.ProbeAsync(path, token);
        if (string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase)
            && info.CompatibleVideo && (info.AudioIndex is null || info.Aac) && MediaCodecs.HasFastStart(path)) return true;
        await cache.PrepareAsync(row, info, 3, percent => { lock (gate) video = video with { Percent = percent }; }, token);
        return false;
    }

    private void SaveVideo()
    {
        var temporary = stateFile + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(video, Json));
            File.Move(temporary, stateFile, true);
        }
        catch (IOException ex) { logger.LogWarning(ex, "Could not persist video preparation progress."); }
    }
}
