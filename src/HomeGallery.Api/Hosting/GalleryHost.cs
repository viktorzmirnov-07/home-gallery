using HomeGallery.Application;

namespace HomeGallery.Api.Hosting;

public sealed class GalleryHost
{
    public GalleryPaths Paths { get; }
    public int Port { get; }
    public bool IsDemo { get; }
    internal PrivateListener Listener { get; }

    public GalleryHost(IConfiguration config)
    {
        var mode = config["Gallery:Mode"] ?? "Standalone";
        IsDemo = mode.Equals("Demo", StringComparison.OrdinalIgnoreCase);
        if (!IsDemo && !mode.Equals("Standalone", StringComparison.OrdinalIgnoreCase) && !mode.Equals("Managed", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unknown Gallery mode.");
        Port = config.GetValue<int?>("Gallery:Port") ?? (IsDemo ? 8111 : 8091);
        Listener = new PrivateListener(Port, config.GetValue<int?>("Gallery:ProxyPort"), config["Gallery:PrivateOrigin"]);
        var home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HomeGallery");
        if (IsDemo) home = Path.Combine(home, "Demo");
        string Resolve(string key, string fallback) => Path.GetFullPath(config["Gallery:" + key] ??
            Path.Combine(home, fallback));
        var root = Resolve("Root", "library");
        if (!IsDemo && config["Gallery:Root"] is null) Directory.CreateDirectory(root);
        Paths = new(root, Resolve("State", "state"))
        {
            ProtectExternalOriginals = IsDemo || config.GetValue<bool>("Gallery:ProtectExternalOriginals")
        };
        if (!Directory.Exists(Paths.Root) && (IsDemo || !File.Exists(Path.Combine(Paths.State, "library.sqlite"))))
            throw new DirectoryNotFoundException("The initial library root is missing.");
        if (IsDemo)
        {
            var marker = Path.Combine(Paths.Root, ".home-gallery-demo");
            if (!File.Exists(marker) || File.ReadAllText(marker).Trim() != "HomeGallery synthetic demo v1")
                throw new InvalidDataException("The demo requires a generated library. Run scripts/New-DemoLibrary.ps1.");
        }

    }

    public async Task AuthenticateAsync(HttpContext context, RequestDelegate next)
    {
        var req = context.Request;
        if (!Listener.Allows(context))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers.XFrameOptions = "SAMEORIGIN";
        if (!req.Path.StartsWithSegments("/assets"))
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers.CacheControl = "private, no-store";
                return Task.CompletedTask;
            });
        }
        await next(context);
    }
}
