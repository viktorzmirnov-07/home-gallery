using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using HomeGallery.Domain;
using HomeGallery.Infrastructure.Media;
using ImageMagick;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.Formats.Xmp;

namespace HomeGallery.Infrastructure.Catalog;

internal static partial class MediaDateReader
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private const string WallFormat = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF";

    public static MediaDate Read(string path, string kind, long mtime, string ffprobe = "ffprobe", CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        // Open before parsing so a disconnected drive or sharing violation is retried by the indexer.
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        string? captured = null;
        try
        {
            captured = kind == "video" ? VideoDate(file, path, ffprobe, ct) : PhotoDate(file, path);
        }
        catch (Exception e) when (IsInvalidMetadata(e))
        {
            // A damaged or unsupported metadata block should not hide the original media.
        }
        if (captured is not null) return new(captured, kind == "video" ? "video-metadata" : "photo-metadata");
        return FilenameDate(Path.GetFileNameWithoutExtension(path)) is { } filename
            ? new(filename, "filename") : MediaDate.FromModified(mtime);
    }

    private static bool IsInvalidMetadata(Exception error) => error is ImageProcessingException or MetadataException
        or EndOfStreamException or InvalidDataException or FormatException or ArgumentException or OverflowException
        // The parser reports truncated chunks using plain IOException. Filesystem IO errors still propagate.
        || error is IOException && error.TargetSite?.DeclaringType?.Assembly == typeof(ImageMetadataReader).Assembly;

    private static string? PhotoDate(Stream file, string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is ".bmp" or ".gif") return null;
        if (extension is ".heic" or ".heif" or ".avif")
        {
            // Some phones place the HEIF metadata index after mdat. libheif follows the referenced
            // item offsets when pinging the original without decompressing its image pixels.
            try
            {
                using var image = new MagickImage();
                image.Ping(path);
                if (image.GetExifProfile() is { } profile && ExifDate(profile.GetValue(ExifTag.DateTimeOriginal)?.Value,
                    profile.GetValue(ExifTag.SubsecTimeOriginal)?.Value, profile.GetValue(ExifTag.OffsetTimeOriginal)?.Value) is { } stamp)
                    return stamp;
            }
            catch (MagickException) { /* Try the stream metadata reader if this delegate is unavailable. */ }
        }
        var directories = ImageMetadataReader.ReadMetadata(file, path);
        foreach (var exif in directories.OfType<ExifDirectoryBase>())
        {
            // EXIF 2.31 OffsetTimeOriginal is a separate ASCII tag, often absent on older cameras.
            if (ExifDate(exif.GetString(ExifDirectoryBase.TagDateTimeOriginal), exif.GetString(ExifDirectoryBase.TagSubsecondTimeOriginal),
                exif.GetString(0x9011)) is { } stamp) return stamp;
        }
        foreach (var xmp in directories.OfType<XmpDirectory>())
        {
            if (xmp.GetXmpProperties().TryGetValue("exif:DateTimeOriginal", out var original) && ParseTimestamp(original) is { } value)
                return value;
        }
        return null;
    }

    private static string? ExifDate(string? value, string? fraction, string? offset)
    {
        if (!DateTime.TryParseExact(value?.Trim('\0', ' '), "yyyy:MM:dd HH:mm:ss", Invariant, DateTimeStyles.None, out var original))
            return null;
        fraction = fraction?.Trim('\0', ' ');
        if (fraction?.Length > 0 && fraction.All(char.IsAsciiDigit))
            original = original.AddTicks(int.Parse(fraction[..Math.Min(7, fraction.Length)].PadRight(7, '0'), Invariant));
        string wall = original.ToString(WallFormat, Invariant);
        return ParseTimestamp(wall + offset?.Trim('\0', ' ')) ?? wall;
    }

    private static readonly DateTime QuickTimeEpoch = new(1904, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static string? VideoDate(Stream file, string path, string ffprobe, CancellationToken ct)
    {
        string demuxer = Path.GetExtension(path).ToLowerInvariant() switch { ".avi" => "avi", ".mkv" or ".webm" => "matroska", _ => "mov" };
        if (demuxer != "mov") return ProbeDate(path, demuxer, ffprobe, ct);
        string? headerDate = null;
        string? trackDate = null;
        bool hasTextDate = false;
        int remainingAtoms = 8192;
        // Seek over mdat, sample tables and cover art even when moov is at the end of a multi-GB video.
        void ReadAtoms(long length, int depth)
        {
            long end = file.Position + length;
            QuickTimeReader.ProcessAtoms(file, atom =>
            {
                ct.ThrowIfCancellationRequested();
                if (--remainingAtoms <= 0 || atom.BytesLeft < 0 || atom.BytesLeft > end - file.Position)
                {
                    atom.Cancel = true;
                    return;
                }
                switch (atom.TypeString)
                {
                    case "moov" or "udta" or "trak" when depth < 4:
                        ReadAtoms(atom.BytesLeft, depth + 1);
                        break;
                    case "meta" when depth < 4 && atom.BytesLeft >= 8:
                        // ISO FullBox has four version/flags bytes; Apple's original meta starts with a child box.
                        if (atom.Reader.GetUInt32() != 0) file.Position -= 4;
                        ReadAtoms(atom.BytesLeft, depth + 1);
                        break;
                    case "keys" when atom.BytesLeft is > 0 and <= 64 * 1024:
                        var keys = atom.Reader.GetBytes((int)atom.BytesLeft).AsSpan();
                        hasTextDate |= keys.IndexOf("com.apple.quicktime.creationdate"u8) >= 0 || keys.IndexOf("creation_time"u8) >= 0;
                        break;
                    case "mvhd" or "tkhd" when atom.BytesLeft >= 8:
                        byte version = atom.Reader.GetByte();
                        atom.Reader.Skip(3);
                        ulong seconds = version switch { 0 => atom.Reader.GetUInt32(), 1 when atom.BytesLeft >= 8 => atom.Reader.GetUInt64(), _ => 0 };
                        if (seconds > 0 && seconds <= (ulong)((DateTime.MaxValue.Ticks - QuickTimeEpoch.Ticks) / TimeSpan.TicksPerSecond))
                        {
                            var stamp = QuickTimeEpoch.AddSeconds(seconds);
                            if (stamp == DateTime.UnixEpoch) break;
                            string iso = stamp.ToString(WallFormat, Invariant) + "Z";
                            if (atom.TypeString == "mvhd") headerDate = iso;
                            else trackDate ??= iso;
                        }
                        break;
                }
            }, length);
        }
        ReadAtoms(file.Length, 0);
        return (hasTextDate ? ProbeDate(path, demuxer, ffprobe, ct) : null) ?? headerDate ?? trackDate;
    }

    private static string? ProbeDate(string path, string demuxer, string ffprobe, CancellationToken ct)
    {
        JsonDocument doc;
        try
        {
            var json = MediaCodecs.RunAsync(ffprobe, ["-v", "error", "-protocol_whitelist", "file", "-f", demuxer,
            "-probesize", "65536", "-analyzeduration", "100000", "-show_entries",
            "format_tags=com.apple.quicktime.creationdate,creation_time,date,ICRD:stream_tags=creation_time", "-of", "json", path],
                TimeSpan.FromSeconds(8), ct).GetAwaiter().GetResult();
            doc = JsonDocument.Parse(json);
        }
        catch (Exception e) when (e is TimeoutException or FileNotFoundException or InvalidDataException or JsonException)
        {
            return null;
        }
        using var metadata = doc;
        if (doc.RootElement.TryGetProperty("format", out var format) && format.TryGetProperty("tags", out var tags))
        {
            foreach (string key in new[] { "com.apple.quicktime.creationdate", "creation_time", "date", "ICRD" })
                if (tags.TryGetProperty(key, out var value) && ParseTimestamp(value.GetString()) is { } captured)
                    return key == "com.apple.quicktime.creationdate" && captured.EndsWith('Z') ? captured[..^1] + "+00:00" : captured;
        }
        if (doc.RootElement.TryGetProperty("streams", out var streams))
            foreach (var stream in streams.EnumerateArray())
                if (stream.TryGetProperty("tags", out var streamTags) && streamTags.TryGetProperty("creation_time", out var value)
                    && ParseTimestamp(value.GetString()) is { } captured) return captured;
        return null;
    }

    private static string? ParseTimestamp(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", Invariant, DateTimeStyles.None, out _)) return text;
        var match = IsoTimestamp().Match(text);
        if (!match.Success) return null;
        string wall = match.Groups["wall"].Value.Replace(' ', 'T');
        if (!DateTime.TryParseExact(wall, WallFormat, Invariant, DateTimeStyles.None, out var date)) return null;
        string offset = match.Groups["offset"].Value;
        if (offset.Length == 5) offset = offset.Insert(3, ":");
        if (offset.Length > 1 && !DateTimeOffset.TryParseExact(wall + offset, WallFormat + "zzz", Invariant, DateTimeStyles.None, out _)) return null;
        return date.ToString(WallFormat, Invariant) + offset;
    }

    [GeneratedRegex(@"^(?<wall>\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?)(?<offset>Z|[+-]\d{2}:?\d{2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex IsoTimestamp();

    private static string? FilenameDate(string name)
    {
        var match = CameraName().Match(name);
        if (!match.Success) return null;
        string date = match.Groups["date"].Value.Replace("-", "");
        if (!DateOnly.TryParseExact(date, "yyyyMMdd", Invariant, DateTimeStyles.None, out var day)) return null;
        string time = match.Groups["time"].Value;
        if (time.Length == 0) return day.ToString("yyyy-MM-dd", Invariant);
        string digits = time.Replace("-", "").Replace(".", "").Replace(":", "");
        if (!TimeOnly.TryParseExact(digits, "HHmmss", Invariant, DateTimeStyles.None, out var clock)) return null;
        string fraction = match.Groups["fraction"].Value;
        return day.ToString("yyyy-MM-dd", Invariant) + "T" + clock.ToString("HH:mm:ss", Invariant)
            + (fraction.Length > 0 ? "." + fraction : "");
    }

    [GeneratedRegex(@"^(?:(?:IMG|VID|PXL|PANO|MVIMG|PHOTO|VIDEO|SCREENSHOT)[ _-]+)?(?<date>(?:19|20)\d{2}-?\d{2}-?\d{2})(?:[ T_.-]?(?<time>\d{2}[-.:]?\d{2}[-.:]?\d{2})(?:[._]?(?<fraction>\d{3}))?(?=$|[^\d])|(?=$|\s*\(|-WA\d+\b))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CameraName();
}
