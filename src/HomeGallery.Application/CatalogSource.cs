namespace HomeGallery.Application;

public sealed record GallerySection(string Id, string Name, bool Visible, bool IsPrivate = true);
public sealed record SectionSettings(string Name, bool Visible = true, bool? IsPrivate = null);
public sealed record SourceRequest(string Path, string Scope, string Kind, string? Name = null, int Depth = 0);
public sealed record AlbumSettings(string? Name, int Depth);
public sealed record AlbumPrivacy(string AlbumId, bool IsPrivate);
public sealed record CatalogSource(string Id, string Path, string Scope, string Kind, string Name, int Depth, bool Active)
{
    public bool Available => Directory.Exists(Path);
}
