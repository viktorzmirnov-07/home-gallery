using System.Text;
using System.Text.Json;
using HomeGallery.Application;
using HomeGallery.Domain;

namespace HomeGallery.Infrastructure.Catalog;

public sealed record CleanupPlan(string Keep, string[] Remove);
public sealed record CleanupReport(int FilesScanned, long Bytes, CleanupPlan[] Plan, string ReportPath, string? JournalPath, int Removed, int Skipped);

public sealed class ExactCleanup(SqliteGalleryCatalog catalog, GalleryPaths paths)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static bool HasAlbum(MediaItem item) => item.Album.Length > 0 && !item.Rel.Split('/')[..^1]
        .Any(p => string.Join(" ", p.Replace('_', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries)).Equals("locked folder", StringComparison.OrdinalIgnoreCase));

    public async Task<CleanupReport> RunAsync(bool execute, CancellationToken ct)
    {
        catalog.Scan(ct);
        var rows = catalog.All();
        var skipped = new List<object>();
        var hashes = new Dictionary<(long Size, string Digest), List<MediaItem>>();
        foreach (var candidate in rows.Where(item => !item.OriginalReadOnly).GroupBy(r => r.Size).Where(g => g.Count() > 1).SelectMany(g => g))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var key = (candidate.Size, await catalog.HashAsync(candidate, ct));
                if (!hashes.TryGetValue(key, out var group)) hashes[key] = group = [];
                group.Add(candidate);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { skipped.Add(new { candidate.Rel, reason = ex.Message }); }
        }
        var groups = hashes.Values.Where(g => g.Count > 1)
            .Select(g => g.OrderByDescending(HasAlbum).ThenByDescending(x => x.Favorite).ThenBy(x => x.Rel.Count(c => c == '/'))
                .ThenBy(x => x.Rel.Length).ThenBy(x => x.Rel, StringComparer.OrdinalIgnoreCase).ToArray()).ToList();
        var plan = groups.Select(g => new CleanupPlan(g[0].Rel, g.Skip(1).Select(r => r.Rel).ToArray())).ToArray();
        string reports = Path.Combine(paths.State, "reports");
        Directory.CreateDirectory(reports);
        string reportPath = Path.Combine(reports, $"exact-cleanup-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
        string journalPath = Path.ChangeExtension(reportPath, ".jsonl");
        long bytes = groups.Sum(g => (g.Length - 1) * g[0].Size);
        int removed = 0;
        int failed = 0;
        async Task SaveReport()
        {
            var report = new
            {
                mode = execute ? "execute" : "preview",
                root = paths.Root,
                files_scanned = rows.Count,
                groups = groups.Count,
                duplicates = plan.Sum(p => p.Remove.Length),
                bytes,
                skipped,
                plan,
                removed,
                execution_skipped = failed,
                journal = execute ? journalPath : null
            };
            string tmp = reportPath + ".tmp";
            await File.WriteAllTextAsync(tmp, JsonSerializer.Serialize(report, Json), ct);
            File.Move(tmp, reportPath, true);
        }
        await SaveReport();
        if (execute)
        {
            using var stream = new FileStream(journalPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true);
            void Write(object entry)
            {
                writer.WriteLine(JsonSerializer.Serialize(entry, Json));
                writer.Flush();
                stream.Flush(true);
            }
            foreach (var group in groups)
                foreach (var loser in group.Skip(1))
                {
                    ct.ThrowIfCancellationRequested();
                    var keeper = group[0];
                    string token = Guid.NewGuid().ToString("N");
                    try
                    {
                        catalog.VerifyVersion(keeper);
                        catalog.VerifyVersion(loser);
                        using var a = new FileStream(catalog.GetPath(keeper), FileMode.Open, FileAccess.Read, FileShare.Read, 131072, FileOptions.Asynchronous | FileOptions.SequentialScan);
                        using var b = new FileStream(catalog.GetPath(loser), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 131072, FileOptions.Asynchronous | FileOptions.SequentialScan);
                        if (!await IdenticalAsync(a, b, ct)) throw new IOException("Byte comparison differs.");
                        // Flush a recovery token before the move. Restore can also recover an interrupted journal.
                        Write(new { @event = "verified", keep = keeper.Rel, remove = loser.Rel, id = loser.Id, token });
                        catalog.MergeAndTrash(keeper, loser, token);
                        Write(new { @event = "deleted", keep = keeper.Rel, remove = loser.Rel, id = loser.Id, token, bytes = loser.Size });
                        removed++;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or KeyNotFoundException)
                    {
                        failed++;
                        Write(new { @event = "skipped", keep = keeper.Rel, remove = loser.Rel, reason = ex.Message });
                    }
                }
            Write(new { @event = "complete", removed, skipped = failed });
            await SaveReport();
        }
        return new(rows.Count, bytes, plan, reportPath, execute ? journalPath : null, removed, failed + skipped.Count);
    }

    private static async Task<bool> IdenticalAsync(Stream a, Stream b, CancellationToken ct)
    {
        if (a.Length != b.Length) return false;
        byte[] left = new byte[131072], right = new byte[left.Length];
        while (a.Position < a.Length)
        {
            int n = (int)Math.Min(left.Length, a.Length - a.Position);
            await a.ReadExactlyAsync(left.AsMemory(0, n), ct);
            await b.ReadExactlyAsync(right.AsMemory(0, n), ct);
            if (!left.AsSpan(0, n).SequenceEqual(right.AsSpan(0, n))) return false;
        }
        return true;
    }

    public int Restore(string journal, CancellationToken ct)
    {
        // Both the legacy journal and the new write-ahead recovery entries are supported.
        List<string> tokens = [];
        foreach (string line in File.ReadLines(journal))
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line)) continue;
            using var doc = JsonDocument.Parse(line);
            var entry = doc.RootElement;
            if (entry.GetProperty("event").GetString() is "verified" or "deleted" && entry.TryGetProperty("token", out var value) &&
                value.GetString() is { } token) tokens.Add(token);
        }
        int count = 0;
        foreach (var token in tokens.Distinct(StringComparer.Ordinal).Reverse())
        {
            ct.ThrowIfCancellationRequested();
            if (catalog.UndoIfTrashed(token)) count++;
        }
        return count;
    }
}

public sealed partial class SqliteGalleryCatalog
{
    internal void MergeAndTrash(MediaItem keeper, MediaItem loser, string token)
    {
        lock (gate)
        {
            VerifyVersion(keeper); VerifyVersion(loser);
            var a = Get(keeper.Id); var b = Get(loser.Id);
            if (a.Size != keeper.Size || a.Mtime != keeper.Mtime || b.Size != loser.Size || b.Mtime != loser.Mtime)
                throw new IOException("Catalog changed during verification.");
            MoveToTrash(b, token, tx =>
            {
                string tags = JsonSerializer.Serialize(a.CustomTags.Union(b.CustomTags, StringComparer.Ordinal).Order(StringComparer.Ordinal));
                using var merge = Command("UPDATE media SET favorite=$fav,tags=$tags WHERE id=$id", tx, ("$fav", Math.Max(a.Favorite, b.Favorite)), ("$tags", tags), ("$id", a.Id));
                merge.ExecuteNonQuery();
            });
        }
    }

    internal bool UndoIfTrashed(string token)
    {
        lock (gate)
        {
            using var q = Command("SELECT 1 FROM trash WHERE token=$token", null, ("$token", token));
            if (q.ExecuteScalar() is null) return false;
            Undo(token);
            return true;
        }
    }
}
