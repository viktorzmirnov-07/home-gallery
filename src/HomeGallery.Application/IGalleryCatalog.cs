using HomeGallery.Domain;

namespace HomeGallery.Application;

public sealed record GalleryPaths(string Root, string State)
{
    public string? DemoRoot { get; init; }
    public bool ProtectExternalOriginals { get; init; }
}

public interface IGalleryCatalog
{
    MediaItem Get(string id);
    IReadOnlyList<MediaItem> All();
    CatalogSnapshot Snapshot();
    string GetPath(MediaItem item);
    long Revision { get; }
    bool Scanning { get; }
    void Scan(CancellationToken cancellationToken);
    bool SetDuration(MediaItem expected, double seconds);
    bool SetClassification(MediaItem expected, IEnumerable<string> tags);
    MediaItem UpdateMetadata(string id, bool? favorite, string[]? tags, bool customTags = true);
    TrashReceipt Trash(string id);
    MediaItem Undo(string token);
}
