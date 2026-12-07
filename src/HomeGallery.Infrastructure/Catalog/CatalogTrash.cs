using System.Text.Json;
using HomeGallery.Domain;
using Microsoft.Data.Sqlite;

namespace HomeGallery.Infrastructure.Catalog;

public sealed partial class SqliteGalleryCatalog
{
    public TrashReceipt Trash(string id)
    {
        lock (gate) return MoveToTrash(Get(id), Guid.NewGuid().ToString("N"));
    }

    private TrashReceipt MoveToTrash(MediaItem item, string token, Action<SqliteTransaction>? updateKeeper = null)
    {
        files.EnsureWritable(item.Rel);
        string manifest = files.TrashPath(item.Rel, token, "manifest.json");
        Directory.CreateDirectory(Path.GetDirectoryName(manifest)!);
        File.WriteAllText(manifest, JsonSerializer.Serialize(new { id = item.Id, rel = item.Rel }));
        MoveAndCommit(item.Rel, token, false, tx =>
        {
            using var remember = Command("INSERT INTO trash(token,id,rel,created) VALUES($token,$id,$rel,$now)", tx,
                ("$token", token), ("$id", item.Id), ("$rel", item.Rel), ("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000d));
            using var hide = Command("UPDATE media SET present=0 WHERE id=$id AND present=1", tx, ("$id", item.Id));
            remember.ExecuteNonQuery();
            if (hide.ExecuteNonQuery() != 1) throw new KeyNotFoundException("Media not found.");
            updateKeeper?.Invoke(tx);
        });
        return new(token, item.Id);
    }

    public MediaItem Undo(string token)
    {
        if (!Guid.TryParseExact(token, "N", out var guid) || guid.ToString("N") != token)
            throw new ArgumentException("Invalid recovery token.");
        lock (gate)
        {
            string id, rel;
            using (var find = Command("SELECT id,rel FROM trash WHERE token=$token", null, ("$token", token)))
            using (var r = find.ExecuteReader())
            {
                if (!r.Read()) throw new ArgumentException("Recovery record not found.");
                id = r.GetString(0);
                rel = r.GetString(1);
            }
            files.EnsureWritable(rel);
            MoveAndCommit(rel, token, true, tx =>
            {
                using var show = Command("UPDATE media SET present=$present WHERE id=$id", tx, ("$id", id), ("$present", files.HasOwner(rel) ? 1 : 0));
                using var clear = Command("DELETE FROM trash WHERE token=$token", tx, ("$token", token));
                if (show.ExecuteNonQuery() != 1) throw new ArgumentException("Original catalog record is missing.");
                clear.ExecuteNonQuery();
            });
            using var read = Command($"SELECT {Projection} FROM media WHERE id=$id", null, ("$id", id));
            using var reader = read.ExecuteReader();
            return reader.Read() ? Read(reader) : throw new KeyNotFoundException("Media record is missing.");
        }
    }

    private (string Source, string Target) MovePaths(string rel, string token, bool restoring)
    {
        string original = files.Resolve(rel);
        string trash = files.TrashPath(rel, token, Path.GetFileName(original));
        return restoring ? (trash, original) : (original, trash);
    }

    private void ForgetMove(string token, SqliteTransaction? tx = null)
    {
        using var command = Command("DELETE FROM gallery_pending_move WHERE token=$token", tx, ("$token", token));
        command.ExecuteNonQuery();
    }

    private void MoveAndCommit(string rel, string token, bool restoring, Action<SqliteTransaction> update)
    {
        var (source, target) = MovePaths(rel, token, restoring);
        if (File.Exists(target) || Directory.Exists(target)) throw new ArgumentException("Destination path is already occupied.");
        if (!File.Exists(source)) throw new FileNotFoundException("Source file no longer exists.");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using var intent = Command("INSERT INTO gallery_pending_move(token,rel,restoring) VALUES($token,$rel,$restoring)", null,
            ("$token", token), ("$rel", rel), ("$restoring", restoring));
        intent.ExecuteNonQuery();
        bool moved = false;
        try
        {
            using var tx = database.BeginTransaction();
            update(tx);
            ForgetMove(token, tx);
            File.Move(source, target);
            moved = true;
            tx.Commit();
        }
        catch
        {
            if (moved) File.Move(target, source);
            ForgetMove(token);
            throw;
        }
        revision++;
        fileChanges++;
    }

    // SQLite rolls back an interrupted transaction but cannot roll back the filesystem rename.
    // A durable intent exists exactly while the two sides may disagree.
    private void RecoverPendingMoves()
    {
        var pending = new List<(string Token, string Rel, bool Restoring)>();
        using (var find = Command("SELECT token,rel,restoring FROM gallery_pending_move"))
        using (var r = find.ExecuteReader())
            while (r.Read()) pending.Add((r.GetString(0), r.GetString(1), r.GetBoolean(2)));
        foreach (var move in pending)
        {
            if (!files.StorageAvailable(move.Rel) || files.IsReadOnly(move.Rel)) continue;
            var (source, target) = MovePaths(move.Rel, move.Token, move.Restoring);
            if (File.Exists(source) == File.Exists(target))
                throw new IOException($"Cannot reconcile interrupted gallery move {move.Token}. Check both recovery paths.");
            if (!File.Exists(source)) File.Move(target, source);
            ForgetMove(move.Token);
        }
    }
}
