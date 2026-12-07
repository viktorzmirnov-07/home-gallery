using HomeGallery.Application.Media;
using Microsoft.AspNetCore.StaticFiles;

namespace HomeGallery.Api.Endpoints;

public static class MediaEndpoints
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();
    private sealed record VideoRequest(string? Scope);

    public static IEndpointRouteBuilder MapMediaEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMethods("/media/{id}", ["GET", "HEAD"], OpenAsync);
        endpoints.MapPost("/api/video/start", (VideoRequest request, IMediaService media) =>
            Results.Ok(media.StartVideoPreparation(request.Scope ?? "nsfw")));
        endpoints.MapPost("/api/video/stop", (IMediaService media) =>
        {
            media.StopVideoPreparation();
            return Results.Ok(new { ok = true });
        });
        return endpoints;
    }

    private static async Task<IResult> OpenAsync(string id, HttpContext context, IMediaService media,
        CancellationToken cancellationToken)
    {
        var query = context.Request.Query;
        var file = await media.OpenAsync(id, query["mode"].FirstOrDefault() ?? "original",
            context.Request.Headers["X-Gallery-Prefetch"] == "1", cancellationToken);
        context.Response.Headers.CacheControl = query.ContainsKey("v") ? "private,max-age=86400" : "no-cache";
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
