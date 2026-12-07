using System.Diagnostics;
using System.Globalization;
using HomeGallery.Application;
using HomeGallery.Application.Media;
using HomeGallery.Domain;
using Microsoft.Extensions.Hosting;

namespace HomeGallery.Infrastructure.Media;

internal sealed class PlaybackStorageException(string message) : IOException(message);

internal sealed class MediaCache
{
    private readonly IGalleryCatalog catalog;
    private readonly MediaCodecs codecs;
    private readonly CancellationToken shutdown;
    private readonly string directory;
    private readonly MediaWorkQueue previews = new(2, reservedForViewer: 1);
    private readonly MediaWorkQueue playback = new(1);
    private readonly object gate = new();
    private readonly Dictionary<string, DateTimeOffset> failures = new(StringComparer.Ordinal);
    private HashSet<string> available = [];
    private HashSet<string> thumbnails = [];
    private HashSet<string> photos = [];
    private long lastOpen;

    public MediaCache(IGalleryCatalog catalog, MediaCodecs codecs, GalleryPaths paths, IHostApplicationLifetime lifetime)
    {
        this.catalog = catalog;
        this.codecs = codecs;
        shutdown = lifetime.ApplicationStopping;
        directory = Path.Combine(paths.State, "previews");
        Directory.CreateDirectory(directory);
    }

    public bool RecentlyOpened => Volatile.Read(ref lastOpen) != 0 &&
        Stopwatch.GetElapsedTime(Volatile.Read(ref lastOpen)) < TimeSpan.FromSeconds(2);

    public async Task<MediaResponse> OpenAsync(string id, string mode, bool prefetch, CancellationToken caller, bool publicOnly)
    {
        Interlocked.Exchange(ref lastOpen, Stopwatch.GetTimestamp());
        var item = catalog.Get(id, publicOnly);
        var path = catalog.GetPath(item);
        if (!File.Exists(path)) throw new FileNotFoundException("Original media is unavailable.");
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (mode == "thumb")
            path = await PreviewAsync(item, 480, 2, caller);
        else if (mode == "view" && item.Kind == "image" && ext != ".gif")
            path = await PreviewAsync(item, 1920, prefetch ? 1 : 0, caller);
        else if (item.Kind == "video" && mode is "play" or "compat")
        {
            var play = PlaybackPath(item);
            if (File.Exists(play)) path = play;
            else if (mode == "compat" || ext is not (".mp4" or ".webm"))
                path = await PrepareAsync(item, null, 0, null, caller);
        }
        return new(path, item.Name);
    }

    private string PreviewPath(MediaItem item, int width) =>
        Path.Combine(directory, $"{item.Id}-{item.Mtime}-{width}.jpg");

    public string PlaybackPath(MediaItem item) => Path.Combine(directory, $"{item.Id}-{item.Mtime}.mp4");

    public void RefreshInventory(IReadOnlyList<MediaItem> rows)
    {
        // A preview can finish while inventory is enumerating. Reconcile under the same lock as publication.
        var expectedThumbs = rows.Select(r => PreviewPath(r, 480)).ToHashSet(StringComparer.Ordinal);
        var expectedPhotos = rows.Where(r => r.Kind == "image").Select(r => PreviewPath(r, 1920)).ToHashSet(StringComparer.Ordinal);
        lock (gate)
        {
            thumbnails = expectedThumbs;
            photos = expectedPhotos;
            available = Directory.EnumerateFiles(directory, "*.jpg")
                .Where(file => thumbnails.Contains(file) || photos.Contains(file)).ToHashSet(StringComparer.Ordinal);
            foreach (var path in failures.Where(p => p.Value <= DateTimeOffset.UtcNow).Select(p => p.Key).ToArray())
                failures.Remove(path);
        }
    }

    public (PreviewCount Thumbnails, PreviewCount Photos) CountPreviews()
    {
        lock (gate)
        {
            PreviewCount Count(HashSet<string> expected) => new(expected.Count(available.Contains), expected.Count,
                expected.Count(path => !available.Contains(path) && failures.TryGetValue(path, out var until) && until > DateTimeOffset.UtcNow));
            return (Count(thumbnails), Count(photos));
        }
    }

    public bool NeedsPreview(MediaItem item, int width)
    {
        var path = PreviewPath(item, width);
        lock (gate)
            return !available.Contains(path) && !(failures.TryGetValue(path, out var until) && until > DateTimeOffset.UtcNow);
    }

    public Task<string> PreviewAsync(MediaItem item, int width, int priority, CancellationToken caller)
    {
        var target = PreviewPath(item, width);
        if (File.Exists(target)) return Task.FromResult(target);
        lock (gate)
            if (failures.TryGetValue(target, out var until) && until > DateTimeOffset.UtcNow)
                throw new InvalidDataException("Preview unavailable. A retry is scheduled.");
        return previews.RunAsync(target, priority, async () =>
        {
            try
            {
                await CreateAsync(item, target, async (source, temp) =>
                {
                    if (item.Kind == "video") await codecs.FrameAsync(source, temp, width, 0, shutdown);
                    else MediaCodecs.Photo(source, temp, (uint)width);
                });
                if (width is 480 or 1920) lock (gate) available.Add(target);
                return target;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                lock (gate)
                {
                    if (failures.Count >= 2000) failures.Remove(failures.MinBy(pair => pair.Value).Key);
                    failures[target] = DateTimeOffset.UtcNow.AddHours(1);
                }
                throw;
            }
        }, caller);
    }

    public Task<string> PrepareAsync(MediaItem item, VideoInfo? probe, int priority, Action<int>? report, CancellationToken caller)
    {
        var target = PlaybackPath(item);
        return playback.RunAsync(target, priority, () => CreateAsync(item, target, async (source, temp) =>
        {
            if (new DriveInfo(Path.GetPathRoot(directory)!).AvailableFreeSpace < 2L * 1024 * 1024 * 1024)
                throw new PlaybackStorageException("Less than 2 GB free for playback copies.");
            var info = probe ?? await codecs.ProbeAsync(source, shutdown);
            await codecs.PlaybackAsync(source, temp, info, report, shutdown);
        }), caller);
    }

    public async Task<IReadOnlyList<byte[]>> GetTagFramesAsync(MediaItem item, CancellationToken caller)
    {
        if (item.Kind != "video")
            return [await File.ReadAllBytesAsync(await PreviewAsync(item, 768, 2, caller), caller)];
        var seconds = item.Duration ?? 0;
        if (item.Duration is null)
        {
            try { seconds = (await codecs.ProbeAsync(catalog.GetPath(item), caller)).Duration; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or TimeoutException) { }
        }
        var result = new List<byte[]>();
        double[] fractions = seconds > 2 ? [0.1, 0.5, 0.9] : [0];
        foreach (var fraction in fractions)
        {
            var target = Path.Combine(directory, $"{item.Id}-{item.Mtime}-frame-{fraction.ToString(CultureInfo.InvariantCulture)}.jpg");
            await previews.RunAsync(target, 2, () => CreateAsync(item, target, async (source, temp) =>
            {
                var position = Math.Max(0, Math.Min(fraction * seconds, seconds - 1));
                try
                {
                    await codecs.FrameAsync(source, temp, 768, position, shutdown);
                    if (File.Exists(temp) && new FileInfo(temp).Length > 0) return;
                }
                catch (InvalidDataException) when (position > 0) { }
                await codecs.FrameAsync(source, temp, 768, 0, shutdown);
            }), caller);
            result.Add(await File.ReadAllBytesAsync(target, caller));
        }
        return result;
    }

    private async Task<string> CreateAsync(MediaItem item, string target, Func<string, string, Task> write)
    {
        shutdown.ThrowIfCancellationRequested();
        if (File.Exists(target)) return target;
        var source = catalog.GetPath(item);
        var temp = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(target)}-working-{Guid.NewGuid():N}{Path.GetExtension(target)}");
        try
        {
            await write(source, temp);
            shutdown.ThrowIfCancellationRequested();
            if (!File.Exists(temp) || new FileInfo(temp).Length == 0) throw new InvalidDataException("Media processing produced an empty file.");
            var info = new FileInfo(catalog.GetPath(item));
            if (!info.Exists || info.Length != item.Size || (info.LastWriteTimeUtc.Ticks - DateTime.UnixEpoch.Ticks) * 100 != item.Mtime)
                throw new IOException("Original media changed while processing.");
            File.Move(temp, target, overwrite: true);
            return target;
        }
        finally { File.Delete(temp); }
    }

    public Task DrainAsync() => Task.WhenAll(previews.DrainAsync(), playback.DrainAsync());
}
