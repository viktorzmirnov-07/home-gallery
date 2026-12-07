using HomeGallery.Api;
using HomeGallery.Api.Endpoints;
using HomeGallery.Api.Hosting;
using HomeGallery.Application;
using HomeGallery.Application.Media;
using HomeGallery.Infrastructure.Catalog;
using HomeGallery.Infrastructure.Media;
using HomeGallery.Infrastructure.Tagging;

var maintenance = args.FirstOrDefault() == "deduplicate";
var passwordCommand = args.FirstOrDefault() is "set-password" or "setup-password";
var configurationArgs = maintenance ? Array.Empty<string>() : passwordCommand ? args.Skip(1).ToArray() : args;
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = configurationArgs,
    ContentRootPath = AppContext.BaseDirectory,
    WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot")
});
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true).AddEnvironmentVariables().AddCommandLine(configurationArgs);
var host = new GalleryHost(builder.Configuration);
var password = new GalleryPassword(host.Paths.State);
if (passwordCommand) return password.Prompt(args[0] == "setup-password");
var vision = builder.Configuration.GetSection("Tagging").Get<TaggerOptions>() ?? new();
vision.Validate();
Directory.CreateDirectory(host.Paths.State);
using var owner = new FileStream(Path.Combine(host.Paths.State, ".home-gallery.lock"),
    FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
builder.WebHost.ConfigureKestrel(options =>
{
    host.Listener.Bind(options);
    options.Limits.MaxRequestBodySize = 1024 * 1024;
});
builder.Services.AddGallerySignIn(password, host);
builder.Services.AddSingleton(host.Paths);
builder.Services.AddGalleryCatalog();
builder.Services.AddSingleton<DirectoryBrowser>();
builder.Services.AddGalleryMedia();
builder.Services.AddVisionTagging(vision, host.Paths);

await using var app = builder.Build();
if (maintenance) return await CatalogMaintenance.RunAsync(app.Services, args, CancellationToken.None);
app.Use(host.AuthenticateAsync);
app.UseGallerySignIn();
app.UseGalleryErrors();
app.UseDefaultFiles();
// App Manager rewrites strings in legacy text/javascript responses. React Router paths
// inside the bundle must be delivered verbatim at both the root and the module mount.
var staticTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
staticTypes.Mappings[".js"] = "application/ecmascript";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = staticTypes });
app.MapCatalogEndpoints();
app.MapAlbumPrivacy();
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
foreach (var section in new[] { "sections", "library", "sfw", "nsfw", "favorites", "albums", "comics" })
    app.MapFallbackToFile($"/{section}/{{**path}}", "index.html").AllowAnonymous();
foreach (var section in new[] { "duplicates", "tools", "settings" })
    app.MapFallbackToFile($"/{section}/{{**path}}", "index.html");
await app.RunAsync();
return 0;

internal sealed record TagRequest(string? Scope, bool Retag = false, string? Provider = null, string? Model = null);
