using System.Text.Json;
using HomeGallery.Application;
using HomeGallery.Domain;
using Microsoft.Data.Sqlite;

namespace HomeGallery.Infrastructure.Catalog;

public sealed partial class SqliteGalleryCatalog : IGalleryCatalog, IDisposable
{
    private readonly object gate = new();
    private readonly SqliteConnection database;
    private readonly GalleryFiles files;
    private CatalogSnapshot? cached;
    private long revision, fileChanges;
    private int scanning;

    public SqliteGalleryCatalog(GalleryPaths paths)
    {
        files = new(paths);
        Directory.CreateDirectory(paths.State);
        database = new(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(paths.State, "library.sqlite"),
            Pooling = false
        }.ToString());
        database.Open();
        using var init = Command("""
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS media(id TEXT PRIMARY KEY,rel TEXT UNIQUE,kind TEXT,scope TEXT,album TEXT,folder_tags TEXT,
              size INTEGER,mtime INTEGER,present INTEGER DEFAULT 1,favorite INTEGER DEFAULT 0,tags TEXT DEFAULT '[]',
              tagged INTEGER DEFAULT 0,hash TEXT,dhash TEXT,color TEXT,aspect REAL,duration REAL);
            CREATE TABLE IF NOT EXISTS trash(token TEXT PRIMARY KEY,id TEXT,rel TEXT,created REAL);
            CREATE TABLE IF NOT EXISTS gallery_pending_move(token TEXT PRIMARY KEY,rel TEXT NOT NULL,restoring INTEGER NOT NULL);
            """);
        init.ExecuteNonQuery();
        using var column = Command("SELECT count(*) FROM pragma_table_info('media') WHERE name='duration'");
        if ((long)column.ExecuteScalar()! == 0)
        {
            using var upgrade = Command("ALTER TABLE media ADD COLUMN duration REAL");
            upgrade.ExecuteNonQuery();
        }
        RecoverPendingMoves();
    }

    private SqliteCommand Command(string sql, SqliteTransaction? tx = null, params (string, object?)[] values)
    {
        var command = database.CreateCommand();
        command.CommandText = sql;
        command.Transaction = tx;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    private const string Projection = "id,rel,kind,scope,album,size,mtime,favorite,tagged,duration,folder_tags,tags";
    private static string[] ReadTags(string json) =>
        (JsonSerializer.Deserialize<string[]>(json) ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    private static MediaItem Read(SqliteDataReader r) => new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
        r.GetString(4), r.GetInt64(5), r.GetInt64(6), r.GetInt32(7), r.GetInt32(8), r.IsDBNull(9) ? null : r.GetDouble(9),
        ReadTags(r.GetString(10)), ReadTags(r.GetString(11)));

    public MediaItem Get(string id)
    {
        lock (gate)
        {
            using var q = Command($"SELECT {Projection} FROM media WHERE present=1 AND id=$id", null, ("$id", id));
            using var reader = q.ExecuteReader();
            return reader.Read() ? Read(reader) : throw new KeyNotFoundException("Media not found.");
        }
    }

    public CatalogSnapshot Snapshot()
    {
        lock (gate)
        {
            if (cached?.Revision == revision) return cached;
            var rows = new List<MediaItem>();
            using var q = Command($"SELECT {Projection} FROM media WHERE present=1 ORDER BY mtime DESC,rel");
            using var r = q.ExecuteReader();
            while (r.Read()) rows.Add(Read(r));
            return cached = new(revision, rows.AsReadOnly());
        }
    }

    public IReadOnlyList<MediaItem> All() => Snapshot().Items;
    public string GetPath(MediaItem item) => files.Resolve(item.Rel);
    public long Revision => Interlocked.Read(ref revision);
    public bool Scanning => Volatile.Read(ref scanning) != 0;

    public void Scan(CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref scanning, 1, 0) != 0) return;
        try
        {
            // If a gallery move crosses the filesystem walk, take a fresh inventory before committing it.
            while (true)
            {
                long before = Interlocked.Read(ref fileChanges);
                var inventory = files.Enumerate(cancellationToken).ToList();
                lock (gate)
                {
                    if (before != fileChanges) continue;
                    ApplyInventory(inventory, cancellationToken);
                    return;
                }
            }
        }
        finally { Volatile.Write(ref scanning, 0); }
    }

    private void ApplyInventory(List<ScannedFile> inventory, CancellationToken ct)
    {
        // Reuse IDs from the Python catalog, including paths with Unicode case-fold expansions.
        var existing = new Dictionary<string, (string Id, string Rel, bool Present, long Size, long Mtime)>(StringComparer.OrdinalIgnoreCase);
        using var tx = database.BeginTransaction();
        using (var lookup = Command("SELECT id,rel,present,size,mtime FROM media", tx))
        using (var r = lookup.ExecuteReader())
            while (r.Read()) existing[r.GetString(1)] = (r.GetString(0), r.GetString(1), r.GetBoolean(2), r.GetInt64(3), r.GetInt64(4));

        using var upsert = Command("""
            INSERT INTO media(id,rel,kind,scope,album,folder_tags,size,mtime) VALUES($id,$rel,$kind,$scope,$album,$folders,$size,$mtime)
            ON CONFLICT(id) DO UPDATE SET rel=excluded.rel,kind=excluded.kind,present=1,scope=excluded.scope,album=excluded.album,
                folder_tags=excluded.folder_tags,
                duration=CASE WHEN size=excluded.size AND mtime=excluded.mtime THEN duration END,
                hash=CASE WHEN size=excluded.size AND mtime=excluded.mtime THEN hash END,
                dhash=CASE WHEN size=excluded.size AND mtime=excluded.mtime THEN dhash END,
                color=CASE WHEN size=excluded.size AND mtime=excluded.mtime THEN color END,
                aspect=CASE WHEN size=excluded.size AND mtime=excluded.mtime THEN aspect END,
                tagged=CASE WHEN size=excluded.size AND mtime=excluded.mtime THEN tagged ELSE 0 END,
                size=excluded.size,mtime=excluded.mtime
            WHERE present=0 OR rel<>excluded.rel OR kind<>excluded.kind OR scope<>excluded.scope OR album<>excluded.album
                OR folder_tags<>excluded.folder_tags OR size<>excluded.size OR mtime<>excluded.mtime
            """, tx);
        foreach (string param in new[] { "$id", "$rel", "$kind", "$scope", "$album", "$folders", "$size", "$mtime" })
            upsert.Parameters.Add(new SqliteParameter { ParameterName = param });
        int changes = 0;
        foreach (var item in inventory)
        {
            ct.ThrowIfCancellationRequested();
            bool known = existing.Remove(item.Rel, out var old);
            // The remaining scanned metadata is derived entirely from the relative path.
            if (known && old.Present && old.Rel == item.Rel && old.Size == item.Size && old.Mtime == item.Mtime) continue;
            upsert.Parameters["$id"].Value = known ? old.Id : GalleryFiles.Identity(item.Rel);
            upsert.Parameters["$rel"].Value = item.Rel;
            upsert.Parameters["$kind"].Value = item.Kind;
            upsert.Parameters["$scope"].Value = item.Scope;
            upsert.Parameters["$album"].Value = item.Album;
            upsert.Parameters["$folders"].Value = JsonSerializer.Serialize(item.Folders);
            upsert.Parameters["$size"].Value = item.Size;
            upsert.Parameters["$mtime"].Value = item.Mtime;
            changes += upsert.ExecuteNonQuery();
        }
        using var hide = Command("UPDATE media SET present=0 WHERE id=$id", tx, ("$id", ""));
        foreach (var absent in existing.Values.Where(x => x.Present))
        {
            ct.ThrowIfCancellationRequested();
            hide.Parameters["$id"].Value = absent.Id;
            changes += hide.ExecuteNonQuery();
        }
        tx.Commit();
        if (changes > 0) revision++;
    }

    public bool SetDuration(MediaItem expected, double seconds)
    {
        if (seconds < 0 || !double.IsFinite(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        lock (gate)
        {
            using var q = Command("""
                UPDATE media SET duration=$v WHERE id=$id AND size=$size AND mtime=$mtime AND present=1 AND duration IS NULL
                """, null, ("$v", seconds), ("$id", expected.Id), ("$size", expected.Size), ("$mtime", expected.Mtime));
            if (q.ExecuteNonQuery() == 0) return false;
            revision++;
            return true;
        }
    }

    public bool SetClassification(MediaItem expected, IEnumerable<string> tags)
    {
        lock (gate)
        {
            MediaItem current;
            try { current = Get(expected.Id); } catch (KeyNotFoundException) { return false; }
            if (current.Mtime != expected.Mtime || current.Size != expected.Size) return false;
            var merged = current.CustomTags.Concat(tags).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
            using var q = Command("UPDATE media SET tags=$tags, tagged=1 WHERE id=$id", null, ("$tags", JsonSerializer.Serialize(merged)), ("$id", expected.Id));
            q.ExecuteNonQuery();
            revision++;
            return true;
        }
    }

    public MediaItem UpdateMetadata(string id, bool? favorite, string[]? tags, bool customTags = true)
    {
        if (tags?.Length > 100 || tags?.Any(x => x is null) == true) throw new ArgumentException("Use up to 100 text tags.");
        lock (gate)
        {
            var current = Get(id);
            if (tags is null && favorite is null) return current;
            IEnumerable<string> values = current.CustomTags;
            if (tags is not null)
            {
                values = tags.Select(x => x.Trim()).Where(x => x.Length > 0).Select(x => x[..Math.Min(x.Length, 80)])
                    .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
                if (!customTags) values = values.Except(current.FolderTags.Append(current.Scope), StringComparer.Ordinal);
            }
            using var q = Command("UPDATE media SET tags=$tags,favorite=$favorite WHERE id=$id", null,
                ("$tags", JsonSerializer.Serialize(values)), ("$favorite", favorite.HasValue ? (favorite.Value ? 1 : 0) : current.Favorite), ("$id", id));
            q.ExecuteNonQuery();
            revision++;
            return Get(id);
        }
    }

    public void Dispose() => database.Dispose();
}
