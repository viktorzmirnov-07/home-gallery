using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ImageMagick;
using Microsoft.Extensions.Configuration;

namespace HomeGallery.Infrastructure.Media;

internal sealed record VideoInfo(int VideoIndex, bool CompatibleVideo, int? AudioIndex, bool Aac, double Duration);

internal sealed class MediaCodecs(IConfiguration configuration)
{
    private readonly string ffmpeg = configuration["Gallery:FFmpeg"] ?? "ffmpeg";
    private readonly string ffprobe = configuration["Gallery:FFprobe"] ?? "ffprobe";

    public static void Photo(string source, string target, uint width)
    {
        using var file = File.OpenRead(source);
        using var image = new MagickImage(file, new MagickReadSettings { FrameIndex = 0, FrameCount = 1 });
        image.AutoOrient();
        if (image.Width > width || image.Height > width) image.Thumbnail(width, width);
        image.ColorSpace = ColorSpace.sRGB;
        image.Alpha(AlphaAction.Remove);
        image.Strip();
        image.Quality = 82;
        image.Write(target, MagickFormat.Jpeg);
    }

    public async Task<VideoInfo> ProbeAsync(string source, CancellationToken token)
    {
        var json = await RunAsync(ffprobe, ["-v", "error", "-protocol_whitelist", "file", "-show_streams",
            "-show_format", "-of", "json", source], TimeSpan.FromSeconds(20), token);
        using var document = JsonDocument.Parse(json);
        var streams = document.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        var video = streams.FirstOrDefault(s => Text(s, "codec_type") == "video" &&
            !(s.TryGetProperty("disposition", out var flags) && flags.TryGetProperty("attached_pic", out var cover) && cover.GetInt32() == 1));
        if (video.ValueKind == JsonValueKind.Undefined) throw new InvalidDataException("No video stream.");
        var audio = streams.FirstOrDefault(s => Text(s, "codec_type") == "audio");
        var duration = Text(document.RootElement.GetProperty("format"), "duration") ?? Text(video, "duration");
        double.TryParse(duration, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds);
        return new(video.GetProperty("index").GetInt32(),
            Text(video, "codec_name") == "h264" && Text(video, "pix_fmt") is "yuv420p" or "yuvj420p",
            audio.ValueKind == JsonValueKind.Undefined ? null : audio.GetProperty("index").GetInt32(),
            audio.ValueKind != JsonValueKind.Undefined && Text(audio, "codec_name") == "aac",
            double.IsFinite(seconds) && seconds > 0 ? seconds : 0);
    }

    private static string? Text(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) ? value.GetString() : null;

    public Task FrameAsync(string source, string target, int width, double time, CancellationToken token)
    {
        return RunAsync(ffmpeg, ["-nostdin", "-hide_banner", "-loglevel", "error", "-threads", "1", "-y",
            "-ss", time.ToString("0.######", CultureInfo.InvariantCulture), "-protocol_whitelist", "file", "-i", source,
            "-map", "0:V:0", "-frames:v", "1", "-vf", $"scale={width}:{width}:force_original_aspect_ratio=decrease",
            "-q:v", "3", "-update", "1", target], TimeSpan.FromSeconds(30), token);
    }

    public Task PlaybackAsync(string source, string target, VideoInfo info, Action<int>? progress, CancellationToken token)
    {
        List<string> args = ["-nostdin", "-hide_banner", "-loglevel", "error", "-nostats", "-progress", "pipe:1",
            "-y", "-protocol_whitelist", "file", "-i", source, "-map", $"0:{info.VideoIndex}"];
        if (info.AudioIndex is { } index) args.AddRange(["-map", $"0:{index}"]);
        if (info.CompatibleVideo) args.AddRange(["-c:v", "copy"]);
        else args.AddRange(["-vf", "scale='min(1280,iw)':'min(1280,ih)':force_original_aspect_ratio=decrease:force_divisible_by=2",
            "-c:v", "libx264", "-threads", "2", "-preset", "veryfast", "-crf", "24", "-pix_fmt", "yuv420p"]);
        args.AddRange(["-c:a", info.Aac ? "copy" : "aac", "-movflags", "+faststart", target]);
        return RunAsync(ffmpeg, args, TimeSpan.FromHours(2), token, line =>
        {
            const string key = "out_time_us=";
            if (progress != null && info.Duration > 0 && line.StartsWith(key, StringComparison.Ordinal)
                && long.TryParse(line.AsSpan(key.Length), out var us))
                progress(Math.Clamp((int)Math.Round(us / 1e6 / info.Duration * 100), 0, 99));
        });
    }

    public static bool HasFastStart(string file)
    {
        using var stream = File.OpenRead(file);
        Span<byte> header = stackalloc byte[8];
        while (stream.Length - stream.Position >= header.Length)
        {
            var start = stream.Position;
            stream.ReadExactly(header);
            long size = BinaryPrimitives.ReadUInt32BigEndian(header);
            var type = BinaryPrimitives.ReadUInt32BigEndian(header[4..]);
            if (size == 1)
            {
                if (stream.Length - stream.Position < 8) return false;
                stream.ReadExactly(header);
                size = BinaryPrimitives.ReadInt64BigEndian(header);
            }
            else if (size == 0) size = stream.Length - start;
            if (size < stream.Position - start || size > stream.Length - start) return false;
            if (type == 0x6d6f6f76) return true; // moov
            if (type == 0x6d646174) return false; // mdat
            stream.Position = start + size;
        }
        return false;
    }

    internal static async Task<string> RunAsync(string executable, IEnumerable<string> args, TimeSpan timeout,
        CancellationToken token, Action<string>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = new Process { StartInfo = start };
        try { process.Start(); }
        catch (Win32Exception ex) { throw new FileNotFoundException($"{Path.GetFileName(executable)} is unavailable.", ex); }
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        lifetime.CancelAfter(timeout);
        using var kill = lifetime.Token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        });
        var output = ReadOutputAsync(process.StandardOutput, progress);
        var error = ReadErrorAsync(process.StandardError);
        await Task.WhenAll(process.WaitForExitAsync(), output, error);
        token.ThrowIfCancellationRequested();
        if (lifetime.IsCancellationRequested) throw new TimeoutException($"{Path.GetFileName(executable)} timed out.");
        if (process.ExitCode != 0) throw new InvalidDataException($"{Path.GetFileName(executable)} failed: {await error}");
        return await output;
    }

    private static async Task<string> ReadOutputAsync(StreamReader reader, Action<string>? progress)
    {
        if (progress is null) return await reader.ReadToEndAsync();
        while (await reader.ReadLineAsync() is { } line) progress(line);
        return "";
    }

    private static async Task<string> ReadErrorAsync(StreamReader reader)
    {
        var result = new StringBuilder();
        var buffer = new char[1024];
        int read;
        while ((read = await reader.ReadAsync(buffer)) > 0)
        {
            result.Append(buffer, 0, read);
            if (result.Length > buffer.Length) result.Remove(0, result.Length - buffer.Length);
        }
        return result.ToString().Trim();
    }
}
