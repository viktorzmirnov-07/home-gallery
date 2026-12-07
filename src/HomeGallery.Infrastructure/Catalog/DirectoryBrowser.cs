using HomeGallery.Application;

namespace HomeGallery.Infrastructure.Catalog;

public sealed record DirectoryEntry(string Name, string Path);
public sealed record DirectoryListing(string? Path, string? Parent, IReadOnlyList<DirectoryEntry> Directories);

public sealed class DirectoryBrowser(GalleryPaths paths)
{
    public DirectoryListing List(string? path, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            var drives = DriveInfo.GetDrives()
                .Select(drive => new DirectoryEntry(drive.Name, drive.RootDirectory.FullName))
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            return new(null, null, drives);
        }

        var current = GalleryDirectory.Normalize(path);
        if (!CanBrowse(current)) throw new ArgumentException("This directory is outside the browsable library locations.");
        GalleryDirectory.EnsureNoLinks(current);
        var directory = new DirectoryInfo(current);
        if (!directory.Exists) throw new DirectoryNotFoundException("This directory is unavailable.");
        var entries = new List<DirectoryEntry>();
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
            IgnoreInaccessible = false
        };
        try
        {
            foreach (var child in directory.EnumerateDirectories("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!child.Name.StartsWith('.') && CanBrowse(child.FullName))
                    entries.Add(new(child.Name, child.FullName));
            }
        }
        catch (UnauthorizedAccessException)
        {
            throw new ArgumentException("Gallery does not have permission to browse that directory.");
        }
        var parent = directory.Parent?.FullName;
        return new(current, parent is not null && CanBrowse(parent) ? parent : null,
            entries.OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    private bool CanBrowse(string path) => !GalleryDirectory.Within(path, paths.State);
}
