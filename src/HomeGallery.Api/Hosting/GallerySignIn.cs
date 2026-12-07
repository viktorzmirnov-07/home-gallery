using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;

namespace HomeGallery.Api.Hosting;

internal static class GallerySignIn
{
    private const string Scheme = CookieAuthenticationDefaults.AuthenticationScheme;
    private const string LoginPath = "/auth/login";
    internal static bool IsUnlocked(this HttpContext context) => context.User.Identity?.IsAuthenticated == true;

    public static void AddGallerySignIn(this IServiceCollection services, GalleryPassword password, GalleryHost host)
    {
        services.AddSingleton(password);
        services.AddAuthentication(Scheme).AddCookie(options =>
        {
            options.Cookie.Name = $"home_gallery_{host.Port}";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromDays(7);
            options.Events.OnValidatePrincipal = context =>
            {
                if (!password.IsCurrent(context.Principal?.FindFirstValue("version"))) context.RejectPrincipal();
                return Task.CompletedTask;
            };
        });
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("gallery-login", ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new()
                {
                    PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
                }));
        });
    }

    public static void UseGallerySignIn(this WebApplication app)
    {
        app.UseRouting();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.Use(async (ctx, next) =>
        {
            var req = ctx.Request;
            var endpoint = ctx.GetEndpoint();
            // StaticFiles handles the root document and the frontend assets outside endpoint routing.
            var publicFile = endpoint is null && (HttpMethods.IsGet(req.Method) || HttpMethods.IsHead(req.Method)) &&
                (req.Path == "/" || req.Path == "/index.html" || req.Path.StartsWithSegments("/assets"));
            if (ctx.IsUnlocked() || publicFile || endpoint?.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            {
                await next(ctx);
                return;
            }
            ctx.Response.Headers.CacheControl = "no-store";
            if (HttpMethods.IsGet(req.Method) && !req.Path.StartsWithSegments("/api") &&
                !req.Path.StartsWithSegments("/media") && !req.Path.StartsWithSegments("/assets") &&
                req.GetTypedHeaders().Accept?.Any(a => a.MediaType.Value == "text/html") == true)
                ctx.Response.Redirect(QueryHelpers.AddQueryString(LoginPath, "next", req.Path + req.QueryString));
            else ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        });

        app.MapGet("/health", () => Results.Ok(new { ok = true, app = "home-gallery" })).AllowAnonymous();
        app.MapGet(LoginPath, (HttpContext ctx, GalleryPassword account) => Form(ctx, account, false)).AllowAnonymous();
        app.MapPost(LoginPath, async (HttpContext ctx, GalleryPassword account) =>
        {
            if (!ctx.Request.HasFormContentType) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
            var form = await ctx.Request.ReadFormAsync(ctx.RequestAborted);
            if (account.Verify(form["password"].ToString()) is not { } version)
                return Form(ctx, account, true);
            var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "gallery"), new Claim("version", version)], Scheme));
            await ctx.SignInAsync(Scheme, user, new AuthenticationProperties { IsPersistent = true });
            return Results.LocalRedirect(ReturnPath(ctx));
        }).RequireRateLimiting("gallery-login").AllowAnonymous();
        app.MapPost("/auth/logout", async (HttpContext ctx) =>
        {
            await ctx.SignOutAsync(Scheme);
            return Results.LocalRedirect("/");
        }).AllowAnonymous();
    }

    private static string ReturnPath(HttpContext ctx)
    {
        var path = ctx.Request.Query["next"].ToString();
        return path.StartsWith('/') && !path.StartsWith("//") && !path.Contains('\\') && !path.Any(char.IsControl)
            ? path : "/";
    }

    private static IResult Form(HttpContext ctx, GalleryPassword account, bool failed)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; form-action 'self'; frame-ancestors 'none'";
        var next = WebUtility.HtmlEncode(QueryHelpers.AddQueryString(LoginPath, "next", ReturnPath(ctx)));
        var fields = account.IsConfigured
            ? $"""<form action="{next}" method="post"><label for="pw">Gallery password</label><input id="pw" name="password" autocomplete="current-password" type="password" maxlength="256" required autofocus><button>Unlock Gallery</button></form>"""
            : "<p>On the Gallery PC, open <strong>Set Home Gallery Password</strong> to create your password. Then reload this page.</p>";
        var error = failed && account.IsConfigured ? "<p role='alert'>Incorrect password. Try again.</p>" : "";
        var html = $$"""
            <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <title>Unlock · Home Gallery</title><style>
            :root{color-scheme:dark;font:16px 'Segoe UI',sans-serif;color:#eef2f5;background:#121416}*{box-sizing:border-box}
            body{min-height:100svh;display:grid;place-items:center;margin:0;padding:16px}main{width:min(100%,24rem);padding:28px;border:1px solid #343a41;border-radius:14px;background:#1b1e22}
            h1{font-size:1.65rem;margin:0 0 20px}form{display:grid;gap:10px}label,p{color:#c1c9d0}input,button{font:inherit;border:1px solid #515a62;border-radius:7px;padding:10px 12px}button{margin-top:6px;background:#d6e4ee;color:#15212a;font-weight:600;cursor:pointer}[role=alert]{color:#ffb4ab}
            a{color:#c0d7ef}
            </style><main><h1>Unlock Home Gallery</h1><p>Enter your password to view private albums and manage settings.</p>{{error}}{{fields}}<p><a href="/">Browse public albums</a></p></main></html>
            """;
        return Results.Content(html, "text/html; charset=utf-8", statusCode: failed ? 401 : 200);
    }
}
