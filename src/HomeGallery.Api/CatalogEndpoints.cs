using System.Threading.Channels;
using HomeGallery.Api.Hosting;
using HomeGallery.Application;
using HomeGallery.Infrastructure.Catalog;

namespace HomeGallery.Api;

public static class CatalogEndpoints
{
    public static IServiceCollection AddGalleryCatalog(this IServiceCollection services)
    {
        services.AddSingleton<SqliteGalleryCatalog>();
        services.AddSingleton<IGalleryCatalog>(sp => sp.GetRequiredService<SqliteGalleryCatalog>());
        services.AddSingleton<DuplicateScanner>();
        services.AddSingleton<GalleryDateWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<GalleryDateWorker>());
        services.AddSingleton<GalleryScanWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<GalleryScanWorker>());
        return services;
    }

    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/session", (HttpContext ctx, IGalleryCatalog catalog) =>
            new { unlocked = ctx.IsUnlocked(), sections = catalog.GetSections(publicOnly: !ctx.IsUnlocked()) }).AllowAnonymous();
        var sections = app.MapGroup("/api/settings/sections");
        sections.MapGet("", (SqliteGalleryCatalog catalog) => catalog.GetSections());
        sections.MapPost("", (SectionSettings body, SqliteGalleryCatalog catalog) => catalog.SaveSection(null, body));
        sections.MapPut("/{id}", (string id, SectionSettings body, SqliteGalleryCatalog catalog) => catalog.SaveSection(id, body));
        var settings = app.MapGroup("/api/settings/sources");
        settings.MapGet("", (SqliteGalleryCatalog catalog, GalleryPaths paths) => new
        { sources = catalog.GetSources(), paths.ProtectExternalOriginals });
        settings.MapPost("", (SourceRequest body, SqliteGalleryCatalog catalog, GalleryScanWorker worker) =>
        {
            var source = catalog.AddSource(body);
            worker.Request();
            return source;
        });
        settings.MapPut("/{id}", (string id, AlbumSettings body, SqliteGalleryCatalog catalog, GalleryScanWorker worker) =>
        {
            var source = catalog.UpdateAlbum(id, body);
            worker.Request();
            return source;
        });
        settings.MapDelete("/{id}", (string id, SqliteGalleryCatalog catalog, GalleryScanWorker worker) =>
        {
            catalog.RemoveSource(id);
            worker.Request();
            return Results.NoContent();
        });
        app.MapGet("/api/items", (HttpContext ctx, IGalleryCatalog catalog) =>
            Query(ctx.Request).Page(catalog.Snapshot(publicOnly: !ctx.IsUnlocked()))).AllowAnonymous();
        app.MapGet("/api/summary", (HttpContext ctx, IGalleryCatalog catalog) =>
            Query(ctx.Request).Summary(catalog.Snapshot(publicOnly: !ctx.IsUnlocked()), catalog.Scanning)).AllowAnonymous();
        app.MapGet("/api/item/{id}", (string id, HttpContext ctx, IGalleryCatalog catalog) =>
            catalog.Get(id, publicOnly: !ctx.IsUnlocked())).AllowAnonymous();
        app.MapPost("/api/metadata", (MetadataBody body, IGalleryCatalog catalog) =>
            catalog.UpdateMetadata(body.Id, body.Favorite, body.CustomTags ?? body.Tags, body.CustomTags is not null));
        app.MapPost("/api/delete", (DeleteBody body, IGalleryCatalog catalog) => catalog.Trash(body.Id));
        app.MapPost("/api/undo", (UndoBody body, IGalleryCatalog catalog) => catalog.Undo(body.Token));
        app.MapPost("/api/scan", (GalleryScanWorker worker) => { worker.Request(); return new { scanning = true }; });
        app.MapGet("/api/duplicates", (DuplicateScanner scanner) => scanner.Results());
        app.MapPost("/api/duplicates/start", (DuplicateBody body, DuplicateScanner scanner) => scanner.Start(body.Scope ?? "all", body.Threshold ?? 95));
        app.MapPost("/api/duplicates/stop", (DuplicateScanner scanner) => { scanner.Stop(); return new { ok = true }; });
        return app;
    }

    private static CatalogQuery Query(HttpRequest req)
    {
        var q = req.Query;
        string? Val(string key) => q.TryGetValue(key, out var value) ? value.ToString() : null;
        int Number(string key, int fallback) => Val(key) is { } text ? int.TryParse(text, out int n) ? n : throw new ArgumentException($"Invalid {key}.") : fallback;
        string scope = Val("scope") ?? "all";
        if (q["favorites"] == "1" && scope == "all")
            throw new ArgumentException("Choose a section to browse its favorites.");
        return new(scope, Val("kind") ?? "all", Val("album"), Val("q") ?? "", Val("favorites") == "1",
            q["tag"].OfType<string>().ToArray(), Val("sort") ?? "newest", Number("offset", 0), Number("limit", 60),
            Val("albumId"), Val("exactAlbum") == "1");
    }

    public sealed record MetadataBody(string Id, bool? Favorite, string[]? Tags, string[]? CustomTags);
    public sealed record DeleteBody(string Id);
    public sealed record UndoBody(string Token);
    public sealed record DuplicateBody(string? Scope, int? Threshold);
}

internal sealed class GalleryScanWorker(IGalleryCatalog catalog, GalleryDateWorker dates, ILogger<GalleryScanWorker> log) : BackgroundService
{
    // Multiple requests during a scan require at most one follow-up inventory.
    private readonly Channel<bool> requests = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
    public void Request() => requests.Writer.TryWrite(true);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                catalog.Scan(stoppingToken);
                dates.Request();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { log.LogWarning(ex, "Gallery scan deferred while a media folder is unavailable."); }
            using var next = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            next.CancelAfter(TimeSpan.FromSeconds(30));
            try { await requests.Reader.ReadAsync(next.Token); }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { }
        }
    }
}
