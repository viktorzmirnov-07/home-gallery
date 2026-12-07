using HomeGallery.Application;

namespace HomeGallery.Infrastructure.Catalog;

public sealed partial class SqliteGalleryCatalog
{
    private readonly GalleryPaths paths;

    private void LoadSources()
    {
        InitializeSections();
        using var create = Command("""
            CREATE TABLE IF NOT EXISTS gallery_sources(id TEXT PRIMARY KEY,path TEXT NOT NULL,scope TEXT NOT NULL,
                kind TEXT NOT NULL,name TEXT NOT NULL,depth INTEGER NOT NULL,active INTEGER NOT NULL);
            """);
        create.ExecuteNonQuery();
        using var count = Command("SELECT COUNT(*) FROM gallery_sources");
        if (Convert.ToInt64(count.ExecuteScalar()) == 0)
        {
            using var tx = database.BeginTransaction();
            foreach (string scope in new[] { "sfw", "nsfw", "comics" })
            {
                string directory = Path.Combine(paths.Root, scope);
                using var insert = Command("""
                    INSERT INTO gallery_sources VALUES($id,$path,$id,'root',$name,0,1)
                    """, tx, ("$id", scope), ("$path", directory), ("$name", Path.GetFileName(directory)));
                insert.ExecuteNonQuery();
            }
            tx.Commit();
        }
        RefreshSources();
    }

    private void RefreshSources()
    {
        using var find = Command("SELECT id,path,scope,kind,name,depth,active FROM gallery_sources ORDER BY rowid");
        using var rows = find.ExecuteReader();
        var sources = new List<CatalogSource>();
        while (rows.Read())
            sources.Add(new(rows.GetString(0), rows.GetString(1), rows.GetString(2), rows.GetString(3),
                rows.GetString(4), rows.GetInt32(5), rows.GetBoolean(6)));
        files.Sources = sources.ToArray();
    }

    public IReadOnlyList<CatalogSource> GetSources() => files.Sources.Where(source => source.Active).ToArray();

    public CatalogSource AddSource(SourceRequest request)
    {
        string path = GalleryDirectory.Normalize(request.Path);
        string scope = request.Scope;
        string kind = request.Kind;
        if (!GetSections().Any(section => section.Id == scope)) throw new ArgumentException("Select a media section.");
        if (kind is not ("root" or "album")) throw new ArgumentException("Choose a scan folder or an album.");
        if (request.Depth < 0 || kind == "root" && request.Depth != 0) throw new ArgumentException("Use a non-negative subalbum depth for an album.");
        string name = request.Name?.Trim() ?? "";
        if (name.Length == 0) name = new DirectoryInfo(path).Name;
        if (name.Length > 180 || name.Any(char.IsControl)) throw new ArgumentException("Enter a shorter folder or album name.");
        GalleryDirectory.ValidateSourceDirectory(path, paths);
        lock (gate)
        {
            CatalogSource? previous = null;
            foreach (var source in files.Sources)
            {
                bool same = string.Equals(source.Path, path, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
                if (source.Kind == kind && same)
                {
                    if (source.Active) throw new InvalidOperationException("This folder is already connected.");
                    previous = source;
                }
                if (!source.Active || !GalleryDirectory.Within(source.Path, path) && !GalleryDirectory.Within(path, source.Path)) continue;
                if (source.Scope != scope) throw new ArgumentException("Overlapping folders must belong to the same media section.");
                if (source.Kind == "album" && kind == "album") throw new ArgumentException("This folder overlaps another linked album.");
            }
            string id = previous?.Id ?? Guid.NewGuid().ToString("N");
            using var save = Command("""
                INSERT INTO gallery_sources(id,path,scope,kind,name,depth,active)
                VALUES($id,$path,$scope,$kind,$name,$depth,1)
                ON CONFLICT(id) DO UPDATE SET scope=$scope,name=$name,depth=$depth,active=1
                """, null, ("$id", id), ("$path", path), ("$scope", scope), ("$kind", kind), ("$name", name), ("$depth", request.Depth));
            save.ExecuteNonQuery();
            RefreshSources();
            fileChanges++;
            revision++;
            return files.Sources.Single(x => x.Id == id);
        }
    }

    public CatalogSource UpdateAlbum(string id, AlbumSettings settings)
    {
        lock (gate)
        {
            var source = files.Sources.FirstOrDefault(s => s.Active && s.Id == id)
                ?? throw new KeyNotFoundException("Album folder not found.");
            if (source.Kind != "album") throw new ArgumentException("Only a linked album has subalbum settings.");
            string name = settings.Name?.Trim() ?? source.Name;
            if (name.Length is 0 or > 180 || name.Any(char.IsControl)) throw new ArgumentException("Enter a valid album name.");
            if (settings.Depth < 0) throw new ArgumentException("Use a non-negative subalbum depth.");
            using var command = Command("UPDATE gallery_sources SET name=$name,depth=$depth WHERE id=$id", null,
                ("$name", name), ("$depth", settings.Depth), ("$id", id));
            command.ExecuteNonQuery();
            RefreshSources();
            fileChanges++;
            revision++;
            return files.Sources.Single(x => x.Id == id);
        }
    }

    public void RemoveSource(string id)
    {
        lock (gate)
        {
            using var tx = database.BeginTransaction();
            using var disable = Command("UPDATE gallery_sources SET active=0 WHERE id=$id AND active=1", tx, ("$id", id));
            if (disable.ExecuteNonQuery() == 0) throw new KeyNotFoundException("Folder not found.");
            // Detach unowned items immediately, retaining metadata and outstanding undo receipts.
            var removed = new List<string>();
            using (var find = Command("SELECT id,rel FROM media WHERE present=1", tx))
            using (var rows = find.ExecuteReader())
                while (rows.Read())
                    if (!files.HasOwner(rows.GetString(1), id)) removed.Add(rows.GetString(0));
            using var hide = Command("UPDATE media SET present=0 WHERE id=$id", tx, ("$id", ""));
            foreach (string absent in removed)
            {
                hide.Parameters["$id"].Value = absent;
                hide.ExecuteNonQuery();
            }
            tx.Commit();
            RefreshSources();
            fileChanges++;
            revision++;
        }
    }
}
