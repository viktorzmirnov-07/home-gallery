using HomeGallery.Domain;

namespace HomeGallery.Application;

public sealed record CatalogQuery(string Scope, string Kind, string? Album, string Text, bool Favorites, string[] Tags,
    string Sort, int Offset, int Limit, string? AlbumId = null, bool ExactAlbum = false)
{
    private IEnumerable<MediaItem> Filter(IReadOnlyList<MediaItem> rows) => rows.Where(r =>
        (Scope == "all" || r.Scope == Scope) && (Kind == "all" || r.Kind == Kind) && MatchesAlbum(r) &&
        (!Favorites || r.Favorite != 0) && Tags.All(t => r.Tags.Contains(t, StringComparer.Ordinal)) &&
        (Text.Length == 0 || string.Join(" ", new[] { r.Name, r.Rel }.Concat(r.Tags)).Contains(Text, StringComparison.OrdinalIgnoreCase)));

    private bool MatchesAlbum(MediaItem item)
    {
        if (AlbumId is null) return Album is null || item.Album == Album;
        return ExactAlbum ? item.AlbumId == AlbumId : item.AlbumTrail.Any(node => node.AlbumId == AlbumId);
    }

    public object Page(CatalogSnapshot snapshot)
    {
        var rows = Filter(snapshot.Items).ToList();
        var natural = NaturalPathComparer.Instance;
        IEnumerable<MediaItem> sorted = Scope == "comics" ? rows.OrderBy(r => r.Rel, natural) : Sort switch
        {
            "name-asc" => rows.OrderBy(r => r.Name, natural).ThenBy(r => r.Rel, natural).ThenBy(r => r.Rel, StringComparer.Ordinal),
            "name-desc" => rows.OrderByDescending(r => r.Name, natural).ThenByDescending(r => r.Rel, natural).ThenByDescending(r => r.Rel, StringComparer.Ordinal),
            "duration-asc" or "duration-desc" => rows.OrderBy(r => !(r.Duration > 0)).ThenBy(r => (r.Duration ?? 0) * (Sort == "duration-asc" ? 1 : -1))
                .ThenByDescending(r => r.Mtime).ThenBy(r => r.Rel, StringComparer.Ordinal),
            "oldest" => rows.OrderBy(r => r.MediaDate.UtcTicks).ThenBy(r => r.Rel, StringComparer.Ordinal),
            _ => rows.OrderByDescending(r => r.MediaDate.UtcTicks).ThenBy(r => r.Rel, StringComparer.Ordinal)
        };
        return new { items = sorted.Skip(Math.Max(0, Offset)).Take(Math.Clamp(Limit, 1, 5000)).ToArray(), total = rows.Count, snapshot.Revision };
    }

    private static object[][] Frequencies(IEnumerable<string> values) => values.GroupBy(x => x, StringComparer.Ordinal)
        .OrderByDescending(g => g.Count()).Select(g => new object[] { g.Key, g.Count() }).ToArray();

    public object Summary(CatalogSnapshot snapshot, bool scanning)
    {
        var rows = Filter(snapshot.Items).ToList();
        var all = snapshot.Items;
        var membership = all.SelectMany(item => item.AlbumTrail.Select(node => (item, node)))
            .ToLookup(entry => entry.node.AlbumId, entry => entry.item);
        var albums = (snapshot.LinkedAlbums ?? []).Concat(all.SelectMany(item => item.AlbumTrail.Select(node => new LinkedAlbum(item.Scope, node))))
            .DistinctBy(entry => entry.Node.AlbumId).OrderBy(entry => entry.Node.Name, StringComparer.OrdinalIgnoreCase)
            .Select(entry =>
            {
                var media = membership[entry.Node.AlbumId];
                var cover = entry.Scope == "comics" ? media.MinBy(r => r.Rel, NaturalPathComparer.Instance)
                    : media.FirstOrDefault(r => r.Kind == "image") ?? media.FirstOrDefault();
                return new
                {
                    entry.Node.Name,
                    entry.Node.AlbumId,
                    entry.Node.ParentId,
                    entry.Scope,
                    isPrivate = snapshot.PrivateAlbumIds?.Contains(entry.Node.AlbumId) == true,
                    count = media.Count(),
                    mtime = media.Select(r => r.Mtime).DefaultIfEmpty(0).Max(),
                    cover = cover?.Id
                };
            }).ToList();
        return new
        {
            comicsAlbums = albums.Where(entry => entry.Scope == "comics"),
            counts = all.GroupBy(r => r.Scope).ToDictionary(g => g.Key, g => g.Count()),
            total = all.Count,
            favorites = all.Count(r => r.Scope == Scope && r.Favorite != 0),
            tags = Frequencies(rows.SelectMany(r => r.Tags)),
            tagGroups = new
            {
                customTags = Frequencies(rows.SelectMany(r => r.CustomTags)),
                folderTags = Frequencies(rows.SelectMany(r => r.FolderTags)),
                libraryTags = Frequencies(rows.SelectMany(r => r.LibraryTags))
            },
            albums = albums.Where(entry => entry.Scope != "comics"),
            scanning,
            snapshot.Revision
        };
    }
}

// Compare numeric runs by significant length and digits to handle long camera sequence numbers without overflow.
internal sealed class NaturalPathComparer : IComparer<string>
{
    public static readonly NaturalPathComparer Instance = new();
    public int Compare(string? x, string? y)
    {
        if (x is null || y is null) return string.CompareOrdinal(x, y);
        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            bool xd = char.IsAsciiDigit(x[i]), yd = char.IsAsciiDigit(y[j]);
            if (xd != yd) return xd ? -1 : 1;
            int a = i, b = j;
            while (i < x.Length && char.IsAsciiDigit(x[i]) == xd) i++;
            while (j < y.Length && char.IsAsciiDigit(y[j]) == yd) j++;
            var xs = x.AsSpan(a, i - a); var ys = y.AsSpan(b, j - b);
            if (xd)
            {
                xs = xs.TrimStart('0'); ys = ys.TrimStart('0');
                if (xs.Length != ys.Length) return xs.Length.CompareTo(ys.Length);
            }
            int cmp = xs.CompareTo(ys, StringComparison.OrdinalIgnoreCase);
            if (cmp != 0) return cmp;
        }
        return (x.Length - i).CompareTo(y.Length - j);
    }
}
