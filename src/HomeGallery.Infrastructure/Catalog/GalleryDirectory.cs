using HomeGallery.Application;

namespace HomeGallery.Infrastructure.Catalog;

public static class GalleryDirectory
{
    public static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new ArgumentException("Enter an absolute folder path.");
        if (OperatingSystem.IsWindows() && (path.StartsWith(@"\\?\", StringComparison.Ordinal) ||
            path.StartsWith(@"\\.\", StringComparison.Ordinal) || path.StartsWith("//?/", StringComparison.Ordinal) ||
            path.StartsWith("//./", StringComparison.Ordinal)))
            throw new ArgumentException("Use a regular folder path.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    public static bool Within(string path, string parent)
    {
        string relative = Path.GetRelativePath(parent, path);
        return !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    public static void EnsureNoLinks(string path)
    {
        for (var entry = new DirectoryInfo(path); entry != null; entry = entry.Parent)
        {
            if ((File.GetAttributes(entry.FullName) & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("Select a folder without symbolic links or junctions.");
        }
    }

    public static void ValidateSourceDirectory(string path, GalleryPaths paths)
    {
        if (Within(path, paths.State) || Within(paths.State, path))
            throw new ArgumentException("Choose a media folder separate from the gallery database and cache.");
        if (!Directory.Exists(path)) throw new ArgumentException("The selected folder is unavailable.");
        for (var entry = new DirectoryInfo(path); entry != null; entry = entry.Parent)
            if (entry.Name.Equals(".gallery-trash", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("The gallery trash directory cannot be used as a media source.");
        EnsureNoLinks(path);
    }
}
