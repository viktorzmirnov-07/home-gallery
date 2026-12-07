using System.Security.Cryptography;
using System.Text;
using HomeGallery.Application;

namespace HomeGallery.Infrastructure.Catalog;

internal sealed class GalleryFiles
{
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg",".jpeg",".png",".webp",".gif",".bmp",".heic",".heif",".avif",".tif",".tiff" };
    private static readonly HashSet<string> Videos = new(StringComparer.OrdinalIgnoreCase)
        { ".mp4",".mov",".mkv",".webm",".m4v",".avi" };
    private readonly string root;

    public GalleryFiles(GalleryPaths paths)
    {
        if (!Path.IsPathFullyQualified(paths.Root)) throw new ArgumentException("An absolute media root is required.");
        root = Path.GetFullPath(paths.Root);
    }

    internal static long Nanoseconds(FileInfo file) => checked((file.LastWriteTimeUtc.Ticks - DateTime.UnixEpoch.Ticks) * 100L);
    internal static string Identity(string relative) => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes(relative.ToLowerInvariant())))[..24];

    private static bool Linked(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    public string Resolve(string relative, bool isTrash = false)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)) throw new ArgumentException("Invalid media path.");
        string[] parts = relative.Replace('\\', '/').Split('/');
        bool trashToken = isTrash && parts.Length == 3 && parts[0] == ".gallery-trash" && Guid.TryParseExact(parts[1], "N", out _);
        if (isTrash && !trashToken) throw new ArgumentException("Invalid recovery path.");
        if (Linked(root)) throw new IOException("The media root is a symbolic link.");
        string path = root;
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            if (part.Length == 0 || (part.StartsWith('.') && !(i == 0 && trashToken)) || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                part.Contains(':') || part.EndsWith(' ') || part.EndsWith('.'))
                throw new ArgumentException("Invalid media path component.");
            path = Path.Combine(path, part);
            if (Linked(path)) throw new IOException("Symbolic links are excluded from the gallery.");
        }
        return path;
    }

    public IEnumerable<ScannedFile> Enumerate(CancellationToken ct)
    {
        if (Linked(root)) throw new IOException("The media root is a symbolic link.");
        foreach (string directory in Directory.EnumerateDirectories(root))
        {
            ct.ThrowIfCancellationRequested();
            string scope = Path.GetFileName(directory).ToLowerInvariant();
            if (scope is not ("sfw" or "nsfw" or "comics") || Linked(directory)) continue;
            var pending = new Stack<string>();
            pending.Push(directory);
            while (pending.TryPop(out string? folder))
            {
                foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                {
                    ct.ThrowIfCancellationRequested();
                    if (entry.Name.StartsWith('.') || (entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (entry is DirectoryInfo) { pending.Push(entry.FullName); continue; }
                    var file = (FileInfo)entry;
                    bool image = Images.Contains(file.Extension);
                    if (!image && !Videos.Contains(file.Extension)) continue;
                    string rel = Path.GetRelativePath(root, file.FullName).Replace('\\', '/');
                    string[] parts = rel.Split('/');
                    if (scope == "comics" && (!image || parts.Length < 3)) continue;
                    string[] folders = scope == "sfw" ? [] : parts[1..^1];
                    string album = scope == "comics" ? string.Join('/', folders) : folders.FirstOrDefault() ?? "";
                    if (!file.Exists) continue;
                    yield return new(rel, image ? "image" : "video", scope, album, folders.Distinct(StringComparer.Ordinal).ToArray(), file.Length, Nanoseconds(file));
                }
            }
        }
    }
}
internal sealed record ScannedFile(string Rel, string Kind, string Scope, string Album, string[] Folders, long Size, long Mtime);
