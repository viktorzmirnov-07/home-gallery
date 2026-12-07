using HomeGallery.Infrastructure.Catalog;

namespace HomeGallery.Api.Endpoints;

public static class DirectoryEndpoints
{
    public static void MapDirectoryBrowser(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/settings/directories", (string? path, DirectoryBrowser browser, CancellationToken ct) =>
            browser.List(path, ct));
    }
}
