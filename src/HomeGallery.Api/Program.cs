using System.Net;
using HomeGallery.Api;
using HomeGallery.Api.Endpoints;
using HomeGallery.Api.Hosting;
using HomeGallery.Application;
using HomeGallery.Application.Media;
using HomeGallery.Infrastructure.Catalog;
using HomeGallery.Infrastructure.Media;
using HomeGallery.Infrastructure.Tagging;

var maintenance = args.FirstOrDefault() == "deduplicate";
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = maintenance ? [] : args,
    ContentRootPath = AppContext.BaseDirectory,
    WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot")
});
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true).AddEnvironmentVariables();
var host = new GalleryHost(builder.Configuration);
var vision = builder.Configuration.GetSection("Tagging").Get<TaggerOptions>() ?? new();
vision.Validate();
Directory.CreateDirectory(host.Paths.State);
using var owner = new FileStream(Path.Combine(host.Paths.State, ".home-gallery.lock"),
    FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
builder.WebHost.ConfigureKestrel(options =>
{
    options.Listen(IPAddress.Loopback, host.Port);
    options.Limits.MaxRequestBodySize = 1024 * 1024;
});
builder.Services.AddSingleton(host.Paths);
builder.Services.AddGalleryCatalog();
builder.Services.AddSingleton<DirectoryBrowser>();
builder.Services.AddGalleryMedia();
builder.Services.AddVisionTagging(vision, host.Paths);

await using var app = builder.Build();
if (maintenance) return await CatalogMaintenance.RunAsync(app.Services, args, CancellationToken.None);
app.Use(host.AuthenticateAsync);
app.Use(async (context, next) =>
{
    try { await next(context); }
    catch (Exception ex) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
    {
        var code = ex switch
        {
            BadHttpRequestException bad => bad.StatusCode,
            KeyNotFoundException or FileNotFoundException or DirectoryNotFoundException => 404,
            ArgumentException or InvalidDataException => 400,
            InvalidOperationException or IOException => 409,
            _ => 500
        };
        if (code == 500) app.Logger.LogError(ex, "Gallery request failed.");
        context.Response.StatusCode = code;
        await context.Response.WriteAsJsonAsync(new { error = code == 500 ? "Gallery request failed." : ex.Message });
    }
});
app.UseDefaultFiles();
// App Manager rewrites strings in legacy text/javascript responses. React Router paths
// inside the bundle must be delivered verbatim at both the root and the module mount.
var staticTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
staticTypes.Mappings[".js"] = "application/ecmascript";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = staticTypes });
app.MapCatalogEndpoints();
app.MapDirectoryBrowser();
app.MapMediaEndpoints();
app.MapVisionEndpoints();
app.MapGet("/api/status", async (IGalleryCatalog catalog, IMediaService media, DuplicateScanner duplicates,
    TaggingService tagging, CancellationToken ct) =>
{
    var state = await media.GetStatusAsync(ct);
    var d = duplicates.Status;
    return new
    {
        tag = tagging.Status,
        taggerReady = await tagging.ReadyAsync(ct),
        duplicates = new { d.Active, d.Done, d.Total, d.Message, d.Threshold },
        catalog.Scanning,
        catalog.Revision,
        state.Previews,
        state.Videos,
        demo = host.IsDemo
    };
});
app.MapPost("/api/tag/start", (TagRequest body, TaggingService tagging) =>
    tagging.Start(body.Scope ?? "", body.Retag, body.Provider, body.Model));
app.MapPost("/api/tag/stop", (TaggingService tagging) => { tagging.RequestStop(); return Results.Ok(new { ok = true }); });
// History links may be opened directly, including comic names with periods or slashes.
foreach (var section in new[] { "library", "sfw", "nsfw", "favorites", "albums", "comics", "duplicates", "tools", "settings" })
    app.MapFallbackToFile($"/{section}/{{**path}}", "index.html");
await app.RunAsync();
return 0;

internal sealed record TagRequest(string? Scope, bool Retag = false, string? Provider = null, string? Model = null);
