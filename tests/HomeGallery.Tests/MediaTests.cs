using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using HomeGallery.Api.Endpoints;
using HomeGallery.Application;
using HomeGallery.Application.Media;
using HomeGallery.Infrastructure.Catalog;
using HomeGallery.Infrastructure.Media;
using ImageMagick;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HomeGallery.Tests;

public sealed class MediaTests
{
    [Fact]
    public async Task Photo_previews_preserve_orientation_aspect_animation_and_legacy_cache()
    {
        await using var fixture = new MediaFixture();
        foreach (var name in new[] { "orientation-6.jpg", "synthetic.heic" })
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", name), fixture.Source(name));
        using (var gif = new MagickImageCollection())
        {
            gif.Add(new MagickImage(MagickColors.Red, 36, 24));
            gif.Add(new MagickImage(MagickColors.Blue, 36, 24));
            gif.Write(fixture.Source("animated.gif"));
        }
        using (var photo = new MagickImage(MagickColors.AliceBlue, 800, 400)) photo.Write(fixture.Source("wide.png"));
        await fixture.StartAsync();
        var service = fixture.Media;

        foreach (var (name, width, height) in new[] { ("orientation-6.jpg", 50, 100), ("synthetic.heic", 100, 50), ("wide.png", 480, 240) })
        {
            var item = fixture.Catalog.All().Single(i => i.Name == name);
            var original = File.ReadAllBytes(fixture.Source(name));
            var paths = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => service.GetThumbnailAsync(item, default)));
            var preview = Assert.Single(paths.Distinct());
            using var decoded = new MagickImage(preview);
            Assert.Equal(MagickFormat.Jpeg, decoded.Format);
            Assert.Equal(((uint)width, (uint)height), (decoded.Width, decoded.Height));
            Assert.Equal($"{item.Id}-{item.Mtime}-480.jpg", Path.GetFileName(preview));
            var timestamp = File.GetLastWriteTimeUtc(preview);
            Assert.Equal(preview, (await service.OpenAsync(item.Id, "thumb", false, default)).Path);
            Assert.Equal(timestamp, File.GetLastWriteTimeUtc(preview));
            Assert.Equal(original, File.ReadAllBytes(fixture.Source(name)));
            Assert.Single(await service.GetTagFramesAsync(item, default));
        }
        var gifItem = fixture.Catalog.All().Single(i => i.Name == "animated.gif");
        Assert.Equal(fixture.Source("animated.gif"), (await service.OpenAsync(gifItem.Id, "view", false, default)).Path);
        var thumb = await service.GetThumbnailAsync(gifItem, default);
        using var still = new MagickImageCollection(thumb);
        Assert.Single(still);

        using var request = new HttpRequestMessage(HttpMethod.Get, $"media/{gifItem.Id}?mode=view&v={gifItem.Mtime}&download=1");
        request.Headers.Range = new RangeHeaderValue(1, 5);
        using var range = await fixture.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.PartialContent, range.StatusCode);
        Assert.Equal("image/gif", range.Content.Headers.ContentType?.MediaType);
        Assert.Equal(1, range.Content.Headers.ContentRange?.From);
        Assert.Equal(5, range.Content.Headers.ContentRange?.To);
        Assert.Equal(File.ReadAllBytes(fixture.Source(gifItem.Name))[1..6], await range.Content.ReadAsByteArrayAsync());
        Assert.Equal("animated.gif", range.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.True(range.Headers.CacheControl?.Private);
        Assert.Equal(TimeSpan.FromDays(1), range.Headers.CacheControl?.MaxAge);
    }

    [Fact]
    public async Task Video_preparation_keeps_faststart_originals_and_caches_playable_copies()
    {
        await using var fixture = new MediaFixture();
        await MakeVideoAsync(fixture.Source("ready.mp4"), "libx264", true);
        await MakeVideoAsync(fixture.Source("slow.mp4"), "libx264", false);
        await MakeVideoAsync(fixture.Source("legacy.avi"), "mpeg4", false);
        var hashes = Directory.GetFiles(Path.GetDirectoryName(fixture.Source("ready.mp4"))!).ToDictionary(p => p,
            p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));
        await fixture.StartAsync();
        var items = fixture.Catalog.All();
        var service = fixture.Media;
        var original = items.Single(i => i.Name == "ready.mp4");
        Assert.Equal(fixture.Source(original.Name), (await service.OpenAsync(original.Id, "play", false, default)).Path);
        using var response = await fixture.Client.PostAsJsonAsync("api/video/start", new { scope = "sfw" });
        response.EnsureSuccessStatusCode();
        var status = await fixture.WaitForAsync(s => !s.Videos.Active);
        Assert.Equal(("Finished", 3, 3, 1, 2, 0), (status.Videos.Phase, status.Videos.Total, status.Videos.Done,
            status.Videos.Direct, status.Videos.Converted, status.Videos.Failed));
        foreach (var item in items.Where(i => i.Name != "ready.mp4"))
        {
            var cached = (await service.OpenAsync(item.Id, "play", false, default)).Path;
            Assert.Equal($"{item.Id}-{item.Mtime}.mp4", Path.GetFileName(cached));
            Assert.True(new FileInfo(cached).Length > 0);
            Assert.Equal(cached, (await service.OpenAsync(item.Id, "compat", false, default)).Path);
        }
        foreach (var pair in hashes) Assert.Equal(pair.Value, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(pair.Key))));
        Assert.All(fixture.Catalog.All(), item => Assert.InRange(item.Duration ?? 0, 2.1, 4.0));
        var frames = await service.GetTagFramesAsync(original, default);
        Assert.Equal(3, frames.Count);
        Assert.All(frames, bytes => { using var image = new MagickImage(bytes); Assert.Equal(MagickFormat.Jpeg, image.Format); });
        using var start = await fixture.Client.PostAsJsonAsync("api/video/start", new { scope = "sfw" });
        start.EnsureSuccessStatusCode();
        using var stop = await fixture.Client.PostAsync("api/video/stop", null);
        stop.EnsureSuccessStatusCode();
        Assert.Equal("Stopped", (await fixture.WaitForAsync(s => !s.Videos.Active)).Videos.Phase);
    }

    [Fact]
    public async Task Warmer_counts_current_versions_skips_existing_caches_and_delays_failed_decodes()
    {
        await using var fixture = new MediaFixture(warm: true);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "orientation-6.jpg"), fixture.Source("valid.jpg"));
        await File.WriteAllTextAsync(fixture.Source("invalid.jpg"), "Synthetic invalid image");
        fixture.Catalog.Scan(default);
        var valid = fixture.Catalog.All().Single(i => i.Name == "valid.jpg");
        var expected = Path.Combine(fixture.Previews, $"{valid.Id}-{valid.Mtime}-480.jpg");
        Directory.CreateDirectory(fixture.Previews);
        File.Copy(fixture.Source("valid.jpg"), expected);
        var unchanged = File.GetLastWriteTimeUtc(expected);
        await File.WriteAllBytesAsync(Path.Combine(fixture.Previews, "stale-480.jpg"), [1, 2, 3]);
        await fixture.StartAsync();
        var status = await fixture.WaitForAsync(s => s.Previews.Phase == "Waiting to retry unavailable previews");
        Assert.Equal((1, 2, 1, 1), (status.Previews.Thumbnails.Ready, status.Previews.Thumbnails.Total,
            status.Previews.Thumbnails.Failed, status.Previews.Thumbnails.Remaining));
        Assert.Equal(1, status.Previews.Photos.Ready);
        Assert.Equal(1, status.Previews.Photos.Failed);
        Assert.Equal(unchanged, File.GetLastWriteTimeUtc(expected));
        var invalid = fixture.Catalog.All().Single(i => i.Name == "invalid.jpg");
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => fixture.Media.GetThumbnailAsync(invalid, default));
        Assert.Contains("retry", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Directory.EnumerateFiles(fixture.Previews, "*-working-*"));
    }

    private static async Task MakeVideoAsync(string path, string encoder, bool faststart)
    {
        var args = new ProcessStartInfo("ffmpeg") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true };
        foreach (var arg in new[] { "-nostdin", "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i",
            "color=c=teal:s=96x64:d=3:r=4", "-pix_fmt", "yuv420p", "-c:v", encoder, "-threads", "1" })
            args.ArgumentList.Add(arg);
        if (faststart) { args.ArgumentList.Add("-movflags"); args.ArgumentList.Add("+faststart"); }
        args.ArgumentList.Add(path);
        using var process = Process.Start(args)!;
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, await errors);
    }

    private sealed class MediaFixture : IAsyncDisposable
    {
        private readonly string directory = Directory.CreateTempSubdirectory("HomeGallery-synthetic-media-").FullName;
        private readonly WebApplication app;
        public IGalleryCatalog Catalog { get; }
        public IMediaService Media => app.Services.GetRequiredService<IMediaService>();
        public HttpClient Client { get; } = new();

        public MediaFixture(bool warm = false)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Source("image"))!);
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Configuration["Gallery:WarmPreviews"] = warm.ToString();
            builder.Services.AddSingleton(new GalleryPaths(Path.Combine(directory, "library"), Path.Combine(directory, "state")));
            builder.Services.AddSingleton<IGalleryCatalog, SqliteGalleryCatalog>();
            builder.Services.AddGalleryMedia();
            app = builder.Build();
            app.MapMediaEndpoints();
            Catalog = app.Services.GetRequiredService<IGalleryCatalog>();
        }

        public string Previews => Path.Combine(directory, "state", "previews");
        public string Source(string name) => Path.Combine(directory, "library", "sfw", name);
        public async Task StartAsync()
        {
            Catalog.Scan(default);
            await app.StartAsync();
            Client.BaseAddress = new Uri(app.Urls.Single());
        }

        public async Task<MediaStatus> WaitForAsync(Func<MediaStatus, bool> condition)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
            while (true)
            {
                var status = await Media.GetStatusAsync(timeout.Token);
                if (condition(status)) return status;
                await Task.Delay(50, timeout.Token);
            }
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.StopAsync();
            await app.DisposeAsync();
            Directory.Delete(directory, recursive: true);
        }
    }
}
