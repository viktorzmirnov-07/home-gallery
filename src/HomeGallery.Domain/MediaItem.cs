namespace HomeGallery.Domain;

public sealed record MediaItem(string Id, string Rel, string Kind, string Scope, string Album,
    long Size, long Mtime, int Favorite, int Tagged, double? Duration, string[] FolderTags, string[] CustomTags,
    MediaDate MediaDate)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public AlbumNode[] AlbumTrail { get; init; } = [];
    public string AlbumId => AlbumTrail.LastOrDefault()?.AlbumId ?? "";
    public bool OriginalReadOnly { get; init; }
    public string Name { get; } = Path.GetFileName(Rel);
    public string[] LibraryTags { get; } = [Scope];
    public string[] Tags { get; } = CustomTags.Concat(FolderTags).Append(Scope).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
}
public sealed record TrashReceipt(string Token, string Id);
public sealed record AlbumNode(string Name, string AlbumId, string? ParentId);
public sealed record LinkedAlbum(string Scope, AlbumNode Node);
public sealed record CatalogSnapshot(long Revision, IReadOnlyList<MediaItem> Items, IReadOnlyList<LinkedAlbum>? LinkedAlbums = null,
    IReadOnlySet<string>? PrivateAlbumIds = null);
