using HomeGallery.Domain;
using Microsoft.Data.Sqlite;

namespace HomeGallery.Infrastructure.Catalog;

public sealed partial class SqliteGalleryCatalog
{
    private sealed record PendingDate(string Id, string Rel, string Kind, long Size, long Mtime);

    private void EnsureMediaDateColumns()
    {
        using var column = Command("SELECT count(*) FROM pragma_table_info('media') WHERE name='media_date'");
        if ((long)column.ExecuteScalar()! != 0) return;
        using var tx = database.BeginTransaction();
        using var upgrade = Command("""
            ALTER TABLE media ADD COLUMN media_date TEXT;
            ALTER TABLE media ADD COLUMN media_date_source TEXT;
            CREATE INDEX media_pending_dates ON media(scope,mtime) WHERE present=1 AND media_date IS NULL;
            """, tx);
        upgrade.ExecuteNonQuery();
        tx.Commit();
    }

    public void IndexMediaDates(CancellationToken ct, string ffprobe = "ffprobe")
    {
        var pending = new List<PendingDate>();
        lock (gate)
        {
            using var q = Command("""
                SELECT id,rel,kind,size,mtime FROM media WHERE present=1 AND media_date IS NULL
                ORDER BY CASE scope WHEN 'sfw' THEN 0 WHEN 'nsfw' THEN 1 ELSE 2 END,mtime DESC,rel
                """);
            using var r = q.ExecuteReader();
            while (r.Read())
                pending.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt64(3), r.GetInt64(4)));
        }

        foreach (var batch in pending.Chunk(64))
        {
            var ready = new List<(PendingDate File, MediaDate Date)>(batch.Length);
            foreach (var item in batch)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var file = new FileInfo(files.Resolve(item.Rel));
                    if (!Matches(file, item)) continue;
                    var date = MediaDateReader.Read(file.FullName, item.Kind, item.Mtime, ffprobe, ct);
                    file.Refresh();
                    if (Matches(file, item)) ready.Add((item, date));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or TimeoutException)
                {
                    // A disconnected source or file moved during the scan can be retried after the next inventory.
                }
            }
            if (ready.Count == 0) continue;
            lock (gate)
            {
                using var tx = database.BeginTransaction();
                using var update = Command("""
                    UPDATE media SET media_date=$value,media_date_source=$source
                    WHERE id=$id AND rel=$rel AND mtime=$mtime AND size=$size AND present=1 AND media_date IS NULL
                    """, tx);
                foreach (string param in new[] { "$id", "$rel", "$size", "$mtime", "$value", "$source" })
                    update.Parameters.Add(new SqliteParameter { ParameterName = param });
                int changes = 0;
                foreach (var (file, date) in ready)
                {
                    ct.ThrowIfCancellationRequested();
                    update.Parameters["$id"].Value = file.Id;
                    update.Parameters["$rel"].Value = file.Rel;
                    update.Parameters["$size"].Value = file.Size;
                    update.Parameters["$mtime"].Value = file.Mtime;
                    update.Parameters["$value"].Value = date.Value;
                    update.Parameters["$source"].Value = date.Source;
                    changes += update.ExecuteNonQuery();
                }
                tx.Commit();
                if (changes > 0) revision++;
            }
        }
    }

    private static bool Matches(FileInfo file, PendingDate item) =>
        file.Exists && file.Length == item.Size && GalleryFiles.Nanoseconds(file) == item.Mtime;
}
