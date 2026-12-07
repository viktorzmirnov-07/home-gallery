using System.Security.Cryptography;
using System.Text;
using HomeGallery.Application;
using HomeGallery.Domain;

namespace HomeGallery.Infrastructure.Catalog;

internal sealed class GalleryFiles(GalleryPaths paths)
{
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg",".jpeg",".png",".webp",".gif",".bmp",".heic",".heif",".avif",".tif",".tiff" };
    private static readonly HashSet<string> Videos = new(StringComparer.OrdinalIgnoreCase)
        { ".mp4",".mov",".mkv",".webm",".m4v",".avi" };
    internal volatile CatalogSource[] Sources = [];

    internal static long Nanoseconds(FileInfo file) => checked((file.LastWriteTimeUtc.Ticks - DateTime.UnixEpoch.Ticks) * 100L);
    internal static string Identity(string relative) => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes(relative.ToLowerInvariant())))[..24];

    private static bool Legacy(string id) => id is "sfw" or "nsfw" or "comics";

    private static bool IsMediaFilename(string name)
    {
        string extension = Path.GetExtension(name);
        return name.Length > extension.Length && (Images.Contains(extension) || Videos.Contains(extension));
    }

    private (string Root, string Local) Storage(string rel)
    {
        var parts = rel.Split('/', 3);
        if (parts[0] != "sources") return (paths.Root, rel);
        if (parts.Length != 3 || Sources.FirstOrDefault(s => s.Id == parts[1]) is not { } source)
            throw new ArgumentException("Unknown media source.");
        return (source.Path, parts[2]);
    }

    private static string CheckedPath(string root, string relative, bool isTrash = false)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)) throw new ArgumentException("Invalid media path.");
        string[] parts = relative.Replace('\\', '/').Split('/');
        bool trashToken = isTrash && parts.Length == 3 && parts[0] == ".gallery-trash" && Guid.TryParseExact(parts[1], "N", out _);
        if (isTrash && !trashToken) throw new ArgumentException("Invalid recovery path.");
        GalleryDirectory.EnsureNoLinks(root);
        string path = root;
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            bool allowedDot = (i == 0 && trashToken) || (i == parts.Length - 1 && IsMediaFilename(part));
            if (part.Length == 0 || (part.StartsWith('.') && !allowedDot) || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                part.Contains(':') || part.EndsWith(' ') || part.EndsWith('.')) throw new ArgumentException("Invalid media path component.");
            path = Path.Combine(path, part);
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Symbolic links are excluded from the gallery.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return path;
    }

    public string Resolve(string rel)
    {
        var (root, local) = Storage(rel);
        return CheckedPath(root, local);
    }

    public string TrashPath(string rel, string token, string name) =>
        CheckedPath(Storage(rel).Root, $".gallery-trash/{token}/{name}", true);

    internal void EnsureWritable(string rel)
    {
        if (IsReadOnly(rel))
            throw new InvalidOperationException("Gallery has read-only access to original files outside the main library folder.");
    }

    internal bool IsReadOnly(string rel) => paths.ProtectExternalOriginals &&
        !GalleryDirectory.Within(FullPath(rel), paths.Root);

    private string FullPath(string rel)
    {
        var (root, local) = Storage(rel);
        return Path.GetFullPath(local, root);
    }

    public bool HasOwner(string rel, string? excludedId = null)
    {
        string path = FullPath(rel);
        return Sources.Any(source => source.Active && source.Id != excludedId && GalleryDirectory.Within(path, source.Path));
    }

    public bool StorageAvailable(string rel)
    {
        var (root, local) = Storage(rel);
        if (root == paths.Root && local.Split('/')[0] is "sfw" or "nsfw" or "comics")
            return Directory.Exists(Path.Combine(root, local.Split('/')[0])) || Directory.Exists(Path.Combine(root, ".gallery-trash"));
        return Directory.Exists(root);
    }

    public bool ShouldRetain(string rel, List<string> unavailable)
    {
        if (unavailable.Count == 0) return false;
        string path = FullPath(rel);
        return unavailable.Any(folder => GalleryDirectory.Within(path, folder));
    }

    public GalleryInventory Enumerate(CancellationToken ct)
    {
        var sources = Sources;
        var active = sources.Where(s => s.Active).ToArray();
        var roots = active.Select(s => s.Path).ToHashSet(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var inventory = new GalleryInventory([], []);
        foreach (string root in roots)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                GalleryDirectory.EnsureNoLinks(root);
                foreach (var file in Walk(root, roots, ct))
                    if (Describe(file, sources, active) is { } record) inventory.Items.Add(record);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // A missing drive or unreadable subtree must not erase indexed items or stall other sources.
                inventory.Unavailable.Add(root);
            }
        }
        return inventory;
    }

    private static IEnumerable<FileInfo> Walk(string root, HashSet<string> roots, CancellationToken ct)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var folder))
        {
            foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                ct.ThrowIfCancellationRequested();
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (entry is DirectoryInfo directory)
                {
                    if (!directory.Name.StartsWith('.') && !roots.Contains(directory.FullName)) pending.Push(directory.FullName);
                }
                else if (entry is FileInfo file && IsMediaFilename(file.Name))
                    yield return file;
            }
        }
    }

    private static ScannedFile? Describe(FileInfo file, CatalogSource[] sources, CatalogSource[] active)
    {
        string full = file.FullName;
        var owner = active.Where(s => GalleryDirectory.Within(full, s.Path))
            .OrderByDescending(s => s.Kind == "album").ThenByDescending(s => s.Path.Length).FirstOrDefault();
        if (owner is null || !file.Exists) return null;
        var folders = Path.GetRelativePath(owner.Path, full).Replace('\\', '/').Split('/')[..^1];
        bool image = Images.Contains(file.Extension);
        if (owner.Scope == "comics" && (!image || folders.Length == 0 && owner.Kind == "root")) return null;
        var trail = AlbumTrail(owner, folders);
        string[] tags = owner.Kind == "album" ? [.. folders.Prepend(owner.Name).Distinct(StringComparer.Ordinal)] : owner.Scope == "sfw" ? [] : [.. folders.Distinct(StringComparer.Ordinal)];
        // The first registered physical mount stays available for path identity after detaching it.
        var mount = sources.First(s => GalleryDirectory.Within(full, s.Path));
        string local = Path.GetRelativePath(mount.Path, full).Replace('\\', '/');
        string rel = Legacy(mount.Id) ? mount.Id + "/" + local : $"sources/{mount.Id}/{local}";
        return new(rel, image ? "image" : "video", owner.Scope, trail, tags, file.Length, Nanoseconds(file));
    }

    private static AlbumNode[] AlbumTrail(CatalogSource owner, string[] folders)
    {
        if (owner.Kind != "album")
        {
            string album = owner.Scope switch { "comics" => string.Join('/', folders), "nsfw" => folders.FirstOrDefault() ?? "", _ => "" };
            return album.Length == 0 ? [] : [new(album, owner.Id + ":" + album, null)];
        }
        string id = owner.Id + ":";
        var trail = new List<AlbumNode> { new(owner.Name, id, null) };
        foreach (string folder in folders.Take(owner.Depth))
        {
            string child = id + "/" + folder;
            trail.Add(new(folder, child, id));
            id = child;
        }
        return trail.ToArray();
    }
}

internal sealed record GalleryInventory(List<ScannedFile> Items, List<string> Unavailable);
internal sealed record ScannedFile(string Rel, string Kind, string Scope, AlbumNode[] AlbumTrail, string[] Folders, long Size, long Mtime)
{
    public string Album => AlbumTrail.LastOrDefault()?.Name ?? "";
}
