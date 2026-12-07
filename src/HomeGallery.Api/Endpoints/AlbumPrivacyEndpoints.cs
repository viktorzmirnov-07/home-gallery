using HomeGallery.Application;
using HomeGallery.Infrastructure.Catalog;

namespace HomeGallery.Api.Endpoints;

public static class AlbumPrivacyEndpoints
{
    public static IEndpointRouteBuilder MapAlbumPrivacy(this IEndpointRouteBuilder endpoints)
    {
        var privacy = endpoints.MapGroup("/api/settings/album-privacy");
        privacy.MapGet("", (SqliteGalleryCatalog catalog) => catalog.GetAlbumPrivacy());
        privacy.MapPut("", (AlbumPrivacy rule, SqliteGalleryCatalog catalog) => catalog.SetAlbumPrivacy(rule));
        return endpoints;
    }
}
