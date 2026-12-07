using System.Text.Json;
using HomeGallery.Application;
using HomeGallery.Application.Media;
using HomeGallery.Domain;
using ImageMagick;

namespace HomeGallery.Infrastructure.Catalog;

public sealed record DuplicateGroup(string[] Ids, string Type, double Match);
public sealed record DuplicateStatus(bool Active = false, int Done = 0, int Total = 0, string Message = "", int Threshold = 95, DuplicateGroup[]? Groups = null);

public sealed class DuplicateScanner : IAsyncDisposable
{
    private readonly SqliteGalleryCatalog catalog;
    private readonly IMediaService media;
    private readonly string statusPath;
    private readonly object gate = new();
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web);
    private DuplicateStatus state = new(Groups: []);
    private Task? job;
    private CancellationTokenSource? cancel;

    public DuplicateScanner(SqliteGalleryCatalog catalog, IMediaService media, GalleryPaths paths)
    {
        this.catalog = catalog;
        this.media = media;
        statusPath = Path.Combine(paths.State, "duplicates.json");
        if (!File.Exists(statusPath)) return;
        try { if (JsonSerializer.Deserialize<DuplicateStatus>(File.ReadAllText(statusPath), json) is { } saved) state = saved with { Active = false, Groups = saved.Groups ?? [] }; }
        catch (JsonException) { /* An incomplete old report can be regenerated. */ }
    }

    public DuplicateStatus Status { get { lock (gate) return state; } }
    public DuplicateStatus Results()
    {
        var snapshot = Status;
        if (snapshot.Groups is not { Length: > 0 } groups) return snapshot;
        var live = catalog.All().Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        return snapshot with { Groups = groups.Select(g => g with { Ids = g.Ids.Where(live.Contains).ToArray() }).Where(g => g.Ids.Length > 1).ToArray() };
    }

    public DuplicateStatus Start(string scope, int threshold)
    {
        if (scope != "all" && !catalog.GetSections().Any(section => section.Id == scope) || threshold is < 80 or > 100)
            throw new ArgumentException("Choose a library scope and a visual match from 80 to 100 percent.");
        lock (gate)
        {
            if (state.Active) return state;
            cancel?.Dispose();
            cancel = new();
            state = new(true, 0, 0, "Checking media…", threshold, []);
            var token = cancel.Token;
            job = Task.Run(() => RunAsync(scope, threshold, token));
            return state;
        }
    }

    public void Stop() { lock (gate) cancel?.Cancel(); }

    private void Update(Func<DuplicateStatus, DuplicateStatus> action) { lock (gate) state = action(state); }

    private async Task RunAsync(string scope, int threshold, CancellationToken ct)
    {
        int skipped = 0;
        try
        {
            var rows = catalog.All().Where(r => scope == "all" || r.Scope == scope).ToList();
            Update(s => s with { Total = rows.Count });
            var pictures = new List<(string Id, Fingerprint Value)>();
            foreach (var row in rows)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (row.Kind == "image")
                    {
                        var fp = catalog.SavedFingerprint(row);
                        if (fp is null)
                        {
                            fp = Fingerprint.FromPreview(await media.GetThumbnailAsync(row, ct));
                            if (!catalog.SaveFingerprint(row, fp)) continue;
                        }
                        pictures.Add((row.Id, fp));
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException) { skipped++; }
                finally { Update(s => s with { Done = s.Done + 1 }); }
            }
            Update(s => s with { Message = "Checking exact file contents…" });
            var exact = new Dictionary<string, List<string>>();
            foreach (var sizes in rows.GroupBy(r => r.Size).Where(g => g.Count() > 1))
                foreach (var row in sizes)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        string hash = await catalog.HashAsync(row, ct);
                        if (!exact.TryGetValue(hash, out var ids)) exact[hash] = ids = [];
                        ids.Add(row.Id);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { skipped++; }
                }
            var groups = exact.Values.Where(ids => ids.Count > 1).Select(ids => new DuplicateGroup(ids.ToArray(), "exact", 100)).ToList();
            Update(s => s with { Message = "Comparing visual fingerprints…" });
            int maxBits = 128 * (100 - threshold) / 100;
            var clusters = new List<List<(string Id, Fingerprint Value)>>();
            foreach (var picture in pictures)
            {
                ct.ThrowIfCancellationRequested();
                var cluster = clusters.Find(g => g.All(x => picture.Value.Similar(x.Value, maxBits)));
                if (cluster is null) clusters.Add([picture]); else cluster.Add(picture);
            }
            foreach (var cluster in clusters.Where(c => c.Count > 1))
            {
                ct.ThrowIfCancellationRequested();
                var ids = cluster.Select(x => x.Id).ToHashSet();
                bool identical = groups.Any(g => g.Type == "exact" && ids.SetEquals(g.Ids));
                groups.RemoveAll(g => g.Ids.All(ids.Contains));
                int worst = identical ? 0 : cluster.Max(a => cluster.Max(b => a.Value.Distance(b.Value)));
                groups.Add(new(ids.ToArray(), identical ? "exact" : "visual", Math.Round(100d * (128 - worst) / 128, 1)));
            }
            var result = Status with { Groups = groups.ToArray(), Active = false, Message = $"{groups.Count} duplicate groups ready" + (skipped == 0 ? "" : $" · {skipped} checks skipped") };
            string temp = statusPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(result, json), ct);
                File.Move(temp, statusPath, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            Update(_ => result);
        }
        catch (OperationCanceledException) { Update(s => s with { Active = false, Message = "Scan stopped." }); }
        catch (Exception) { Update(s => s with { Active = false, Message = "Scan failed. Check the media and state folders." }); }
    }

    public async ValueTask DisposeAsync()
    {
        Task? pending;
        lock (gate) { cancel?.Cancel(); pending = job; }
        if (pending != null) await pending;
        cancel?.Dispose();
    }
}
