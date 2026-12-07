using System.Net;
using System.Security.Cryptography;
using System.Text;
using HomeGallery.Application;

namespace HomeGallery.Api.Hosting;

public sealed class GalleryHost
{
    public GalleryPaths Paths { get; }
    public int Port { get; }
    public bool IsDemo { get; }
    private readonly byte[]? hubKey;

    public GalleryHost(IConfiguration config)
    {
        var mode = config["Gallery:Mode"] ?? "Demo";
        IsDemo = mode.Equals("Demo", StringComparison.OrdinalIgnoreCase);
        if (!IsDemo && !mode.Equals("Managed", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unknown Gallery mode.");
        Port = config.GetValue<int?>("Gallery:Port") ?? (IsDemo ? 8111 : 8091);
        var demo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HomeGallery", "Demo");
        string Resolve(string key, string fallback) => Path.GetFullPath(config["Gallery:" + key] ??
            (IsDemo ? Path.Combine(demo, fallback) : throw new InvalidDataException("Configure Gallery:" + key + " for managed operation.")));
        var root = Resolve("Root", "library");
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
        else
        {
            hubKey = Encoding.UTF8.GetBytes(File.ReadAllText(config["Gallery:HubKeyPath"] ??
                throw new InvalidDataException("Configure the App Manager key file.")).Trim());
            if (hubKey.Length == 0) throw new InvalidDataException("The App Manager key file is empty.");
        }
    }

    public async Task AuthenticateAsync(HttpContext context, RequestDelegate next)
    {
        var req = context.Request;
        if (context.Connection.RemoteIpAddress is not { } ip || !IPAddress.IsLoopback(ip) ||
            req.Host.Host is not ("localhost" or "127.0.0.1") || req.Host.Port != Port ||
            (!IsDemo && !CryptographicOperations.FixedTimeEquals(hubKey!, Encoding.UTF8.GetBytes(req.Headers["X-Hub-Internal-Key"].ToString()))))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!HttpMethods.IsGet(req.Method) && !HttpMethods.IsHead(req.Method) &&
            !string.Equals(req.Headers.Origin.ToString(), "http://" + req.Host, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers.XFrameOptions = "SAMEORIGIN";
        context.Response.Headers.CacheControl = req.Path.StartsWithSegments("/api/settings") ? "no-store" : "private, no-cache";
        await next(context);
    }
}
