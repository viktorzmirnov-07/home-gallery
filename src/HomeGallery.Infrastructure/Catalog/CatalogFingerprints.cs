using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using HomeGallery.Domain;
using ImageMagick;

namespace HomeGallery.Infrastructure.Catalog;

internal sealed record Fingerprint(UInt128 Hash, byte[] Color, double Aspect)
{
    public static Fingerprint FromPreview(string path)
    {
        using var original = new MagickImage(path);
        original.ColorSpace = ColorSpace.sRGB;
        byte[] Resize(int w, int h)
        {
            using var copy = original.Clone();
            copy.FilterType = FilterType.Cubic;
            copy.Resize(new MagickGeometry((uint)w, (uint)h) { IgnoreAspectRatio = true });
            using var pixels = copy.GetPixels();
            return pixels.ToByteArray(PixelMapping.RGB) ?? throw new InvalidDataException("Cannot decode preview pixels.");
        }
        static int Gray(byte[] rgb, int i) => (rgb[i * 3] * 299 + rgb[i * 3 + 1] * 587 + rgb[i * 3 + 2] * 114 + 500) / 1000;
        UInt128 fingerprint = 0;
        foreach (bool horizontal in new[] { true, false })
        {
            int width = horizontal ? 9 : 8;
            byte[] rgb = Resize(width, horizontal ? 8 : 9);
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    int i = y * width + x;
                    fingerprint = (fingerprint << 1) | (uint)(Gray(rgb, i) > Gray(rgb, i + (horizontal ? 1 : width)) ? 1 : 0);
                }
        }
        return new(fingerprint, Resize(1, 1), (double)original.Width / original.Height);
    }

    public int Distance(Fingerprint other)
    {
        UInt128 diff = Hash ^ other.Hash;
        return BitOperations.PopCount((ulong)(diff >> 64)) + BitOperations.PopCount((ulong)diff);
    }
    public bool Similar(Fingerprint other, int bits) => Math.Abs(Aspect / other.Aspect - 1) <= 0.1 && Distance(other) <= bits &&
        Math.Abs(Color[0] - other.Color[0]) <= 30 && Math.Abs(Color[1] - other.Color[1]) <= 30 && Math.Abs(Color[2] - other.Color[2]) <= 30;
}

public sealed partial class SqliteGalleryCatalog
{
    internal void VerifyVersion(MediaItem item)
    {
        var file = new FileInfo(GetPath(item));
        if (!file.Exists || file.Length != item.Size || GalleryFiles.Nanoseconds(file) != item.Mtime)
            throw new IOException("File changed since inventory.");
    }

    private const string VersionMatch = " WHERE id=$id AND mtime=$mtime AND size=$size AND present=1";
    private static (string, object?)[] Version(MediaItem m) => [("$id", m.Id), ("$mtime", m.Mtime), ("$size", m.Size)];

    internal async Task<string> HashAsync(MediaItem item, CancellationToken ct)
    {
        VerifyVersion(item);
        lock (gate)
        {
            using var q = Command("SELECT hash FROM media" + VersionMatch, null, Version(item));
            if (q.ExecuteScalar() is string { Length: 64 } cachedHash) return cachedHash;
        }
        using var stream = new FileStream(GetPath(item), FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        string digest = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
        VerifyVersion(item);
        lock (gate)
        {
            using var q = Command("UPDATE media SET hash=$hash" + VersionMatch, null, [.. Version(item), ("$hash", digest)]);
            if (q.ExecuteNonQuery() != 1) throw new IOException("File changed during hashing.");
        }
        return digest;
    }

    internal Fingerprint? SavedFingerprint(MediaItem item)
    {
        lock (gate)
        {
            using var q = Command("SELECT dhash,color,aspect FROM media" + VersionMatch, null, Version(item));
            using var reader = q.ExecuteReader();
            if (!reader.Read() || reader.IsDBNull(0) || reader.IsDBNull(1) || reader.IsDBNull(2)) return null;
            if (!UInt128.TryParse(reader.GetString(0), System.Globalization.NumberStyles.HexNumber, null, out UInt128 bits)) return null;
            var channels = JsonSerializer.Deserialize<double[]>(reader.GetString(1));
            if (channels is not { Length: 3 } || channels.Any(x => x < 0 || x > 255) || reader.GetDouble(2) <= 0) return null;
            return new(bits, channels.Select(x => (byte)Math.Round(x)).ToArray(), reader.GetDouble(2));
        }
    }

    internal bool SaveFingerprint(MediaItem item, Fingerprint value)
    {
        VerifyVersion(item);
        lock (gate)
        {
            using var q = Command("UPDATE media SET dhash=$hash,color=$rgb,aspect=$aspect" + VersionMatch, null,
                [.. Version(item), ("$hash", value.Hash.ToString("x32")), ("$rgb", JsonSerializer.Serialize(value.Color.Select(x => (int)x))), ("$aspect", value.Aspect)]);
            return q.ExecuteNonQuery() == 1;
        }
    }
}
