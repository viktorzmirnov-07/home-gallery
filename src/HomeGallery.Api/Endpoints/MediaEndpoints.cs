using HomeGallery.Application.Media;
using HomeGallery.Application;
using HomeGallery.Api.Hosting;
using Microsoft.AspNetCore.StaticFiles;

namespace HomeGallery.Api.Endpoints;

public static class MediaEndpoints
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();
    private sealed record VideoRequest(string? Scope);

    public static IEndpointRouteBuilder MapMediaEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMethods("/media/{id}", ["GET", "HEAD"], OpenAsync).AllowAnonymous();
        endpoints.MapPost("/api/video/start", (VideoRequest request, IMediaService media) =>
            Results.Ok(media.StartVideoPreparation(request.Scope ?? "nsfw")));
        endpoints.MapPost("/api/video/stop", (IMediaService media) =>
        {
            media.StopVideoPreparation();
            return Results.Ok(new { ok = true });
        });
        return endpoints;
    }

    private static async Task<IResult> OpenAsync(string id, HttpContext context, IMediaService media, IGalleryCatalog catalog,
        CancellationToken cancellationToken)
    {
        var query = context.Request.Query;
        var publicOnly = !context.IsUnlocked();
        var file = await media.OpenAsync(id, query["mode"].FirstOrDefault() ?? "original",
            context.Request.Headers["X-Gallery-Prefetch"] == "1", cancellationToken, publicOnly);
        // The owner can change album privacy while a preview or playback copy is being prepared.
        if (publicOnly) catalog.Get(id, publicOnly: true);
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        if (!ContentTypes.TryGetContentType(file.Path, out var mime))
            mime = Path.GetExtension(file.Path).ToLowerInvariant() switch
            {
                ".heic" => "image/heic",
                ".heif" => "image/heif",
                ".avif" => "image/avif",
                ".mkv" => "video/x-matroska",
                _ => "application/octet-stream"
            };
        return Results.File(file.Path, mime, query["download"] == "1" ? file.OriginalName : null,
            enableRangeProcessing: true);
    }
}
