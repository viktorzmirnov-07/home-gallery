using HomeGallery.Application;

namespace HomeGallery.Infrastructure.Catalog;

public sealed partial class SqliteGalleryCatalog
{
    public IReadOnlyList<AlbumPrivacy> GetAlbumPrivacy()
    {
        lock (gate)
        {
            using var query = Command("SELECT album_id FROM gallery_private_albums ORDER BY album_id");
            using var reader = query.ExecuteReader();
            var rules = new List<AlbumPrivacy>();
            while (reader.Read()) rules.Add(new(reader.GetString(0), true));
            return rules;
        }
    }

    public AlbumPrivacy SetAlbumPrivacy(AlbumPrivacy rule)
    {
        lock (gate)
        {
            if (string.IsNullOrEmpty(rule.AlbumId)) throw new ArgumentException("Select an album.");
            if (rule.IsPrivate)
            {
                var snapshot = Snapshot();
                if (snapshot.LinkedAlbums?.Any(album => album.Node.AlbumId == rule.AlbumId) != true &&
                    !snapshot.Items.Any(item => item.AlbumTrail.Any(node => node.AlbumId == rule.AlbumId)))
                    throw new KeyNotFoundException("Album not found.");

                using var save = Command("""
                    INSERT INTO gallery_private_albums(album_id,folder) VALUES($id,$folder)
                    ON CONFLICT(album_id) DO UPDATE SET folder=excluded.folder
                    """, null, ("$id", rule.AlbumId), ("$folder", AlbumFolder(rule.AlbumId)));
                save.ExecuteNonQuery();
            }
            else
            {
                using var remove = Command("DELETE FROM gallery_private_albums WHERE album_id=$id", null, ("$id", rule.AlbumId));
                remove.ExecuteNonQuery();
            }
            revision++;
            return rule;
        }
    }

    // Keep the directory boundary even when changing presentation depth, or unlinking
    // an album and viewing its contents through an overlapping scan folder.
    private string AlbumFolder(string albumId)
    {
        var (sourceId, suffix) = albumId.Split(':', 2) switch
        {
            [var source, var relative] => (source, relative.TrimStart('/')),
            _ => throw new InvalidDataException("Invalid catalog album ID.")
        };
        var mount = files.Sources.First(source => source.Id == sourceId);
        return GalleryDirectory.Normalize(Path.Combine(mount.Path, suffix));
    }

    private HashSet<string> ReadPrivateFolders()
    {
        using var query = Command("SELECT folder FROM gallery_private_albums");
        using var reader = query.ExecuteReader();
        var folders = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        while (reader.Read()) folders.Add(reader.GetString(0));
        return folders;
    }

    private static bool InPrivateFolder(string path, HashSet<string> privateFolders)
    {
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
            if (privateFolders.Contains(current)) return true;
        return false;
    }
}
