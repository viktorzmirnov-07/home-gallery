using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using HomeGallery.Api;
using HomeGallery.Api.Endpoints;
using HomeGallery.Api.Hosting;
using HomeGallery.Application;
using HomeGallery.Application.Media;
using HomeGallery.Domain;
using HomeGallery.Infrastructure.Catalog;
using HomeGallery.Infrastructure.Media;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HomeGallery.Tests;

public sealed class SignInTests
{
    [Fact]
    public async Task Guest_browses_public_albums_and_unlock_controls_private_media_and_settings()
    {
        using var scratch = new TestDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scratch.Path, "library")).FullName;
        var state = Directory.CreateDirectory(Path.Combine(scratch.Path, "state")).FullName;
        var album = Directory.CreateDirectory(Path.Combine(root, "sfw", "private-album")).FullName;
        var privateSection = Directory.CreateDirectory(Path.Combine(root, "nsfw")).FullName;
        var photo = Path.Combine(AppContext.BaseDirectory, "Fixtures", "orientation-6.jpg");
        File.Copy(photo, Path.Combine(root, "sfw", "visible.jpg"));
        File.Copy(photo, Path.Combine(album, "hidden.jpg"));
        File.Copy(photo, Path.Combine(privateSection, "private-section.jpg"));

        using var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gallery:State"] = state, ["Gallery:Root"] = root, ["Gallery:Port"] = port.ToString(), ["Gallery:WarmPreviews"] = "false"
        });
        var host = new GalleryHost(builder.Configuration);
        var account = new GalleryPassword(state);
        builder.WebHost.ConfigureKestrel(host.Listener.Bind);
        builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(state));
        builder.Services.AddGallerySignIn(account, host);
        builder.Services.AddSingleton(host.Paths);
        builder.Services.AddGalleryCatalog();
        builder.Services.AddGalleryMedia();
        await using var app = builder.Build();
        app.Use(host.AuthenticateAsync);
        app.UseGallerySignIn();
        app.UseGalleryErrors();
        app.MapGet("/library", () => "Gallery UI").AllowAnonymous();
        app.MapGet("/settings", () => "Settings UI");
        app.MapCatalogEndpoints();
        app.MapMediaEndpoints();
        app.MapAlbumPrivacy();

        var catalog = app.Services.GetRequiredService<SqliteGalleryCatalog>();
        var source = catalog.AddSource(new(album, "sfw", "album", "Private album"));
        catalog.Scan(default);
        catalog.SetAlbumPrivacy(new(source.Id + ":", true));
        var visible = catalog.All().Single(item => item.Name == "visible.jpg");
        var hidden = catalog.All().Single(item => item.Name == "hidden.jpg");
        catalog.UpdateMetadata(hidden.Id, true, ["private-tag"]);
        await app.StartAsync();
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}")
        };
        var origin = client.BaseAddress.GetLeftPart(UriPartial.Authority);
        async Task<HttpResponseMessage> SignIn(string password, string originHeader)
        {
            using var post = new HttpRequestMessage(HttpMethod.Post, "/auth/login?next=%2Fsettings");
            post.Headers.Add("Origin", originHeader);
            post.Content = new FormUrlEncodedContent(new Dictionary<string,string> { ["password"] = password });
            return await client.SendAsync(post);
        }
        try
        {
            Assert.Contains("Set Home Gallery Password", await client.GetStringAsync("/auth/login"));
            Assert.Equal("Gallery UI", await client.GetStringAsync("/library"));
            var session = await client.GetFromJsonAsync<JsonElement>("/api/session");
            Assert.False(session.GetProperty("unlocked").GetBoolean());
            Assert.Equal("sfw", Assert.Single(session.GetProperty("sections").EnumerateArray()).GetProperty("id").GetString());
            var listing = await client.GetFromJsonAsync<JsonElement>("/api/items");
            Assert.Equal(visible.Id, Assert.Single(listing.GetProperty("items").EnumerateArray()).GetProperty("id").GetString());
            var summary = await client.GetStringAsync("/api/summary");
            Assert.DoesNotContain("private-tag", summary);
            Assert.DoesNotContain("Private album", summary);
            Assert.Equal(File.ReadAllBytes(photo), await client.GetByteArrayAsync($"/media/{visible.Id}"));
            foreach (var path in new[] { $"/api/item/{hidden.Id}", $"/media/{hidden.Id}", $"/media/{hidden.Id}?mode=thumb", $"/media/{hidden.Id}?mode=play" })
                Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(path)).StatusCode);
            using (var head = new HttpRequestMessage(HttpMethod.Head, $"/media/{hidden.Id}"))
                Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(head)).StatusCode);
            foreach (var path in new[] { "/api/settings/sections", "/api/settings/album-privacy", "/api/status", "/api/duplicates" })
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
            using (var mutation = new HttpRequestMessage(HttpMethod.Post, "/api/metadata"))
            {
                mutation.Headers.Add("Origin", origin);
                mutation.Content = JsonContent.Create(new { id = visible.Id, favorite = true });
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(mutation)).StatusCode);
            }
            using var deep = new HttpRequestMessage(HttpMethod.Get, "/settings");
            deep.Headers.Accept.ParseAdd("text/html");
            Assert.Equal("/auth/login?next=%2Fsettings", (await client.SendAsync(deep)).Headers.Location?.OriginalString);

            account.Set("first synthetic fixture");
            Assert.Equal(HttpStatusCode.Forbidden, (await SignIn("first synthetic fixture", "https://other.invalid")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn("incorrect", origin)).StatusCode);
            var login = await SignIn("first synthetic fixture", origin);
            Assert.Equal("/settings", login.Headers.Location?.OriginalString);
            Assert.Contains("httponly", login.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal("Settings UI", await client.GetStringAsync("/settings"));
            var unlocked = await client.GetFromJsonAsync<JsonElement>("/api/session");
            Assert.True(unlocked.GetProperty("unlocked").GetBoolean());
            Assert.Equal(3, unlocked.GetProperty("sections").GetArrayLength());
            Assert.Equal(File.ReadAllBytes(photo), await client.GetByteArrayAsync($"/media/{hidden.Id}"));

            using var logout = new HttpRequestMessage(HttpMethod.Post, "/auth/logout");
            logout.Headers.Add("Origin", origin);
            Assert.Equal("/", (await client.SendAsync(logout)).Headers.Location?.OriginalString);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/media/{hidden.Id}")).StatusCode);
            await SignIn("first synthetic fixture", origin);
            account.Set("another synthetic fixture");
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/media/{hidden.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/media/{visible.Id}")).StatusCode);
        }
        finally { await app.StopAsync(); }
    }

    [Theory]
    [InlineData("GET", "thumb")]
    [InlineData("HEAD", "play")]
    public async Task Restricting_album_while_a_guest_request_is_pending_withholds_the_prepared_file(string method, string mode)
    {
        using var scratch = new TestDirectory();
        var root = Directory.CreateDirectory(Path.Combine(scratch.Path, "library")).FullName;
        var folder = Directory.CreateDirectory(Path.Combine(root, "sfw", "Album")).FullName;
        var photo = Path.Combine(folder, "generated.jpg");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "orientation-6.jpg"), photo);
        using var catalog = new SqliteGalleryCatalog(new(root, Path.Combine(scratch.Path, "state")));
        var source = catalog.AddSource(new(folder, "sfw", "album", "Synthetic"));
        catalog.Scan(default);
        var item = Assert.Single(catalog.All());
        var pending = new PendingMedia(catalog, photo);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IGalleryCatalog>(catalog);
        builder.Services.AddSingleton<IMediaService>(pending);
        await using var app = builder.Build();
        app.UseGalleryErrors();
        app.MapMediaEndpoints();
        await app.StartAsync();
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            using var request = new HttpRequestMessage(new HttpMethod(method), $"/media/{item.Id}?mode={mode}");
            var response = client.SendAsync(request);
            await pending.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            catalog.SetAlbumPrivacy(new(source.Id + ":", true));
            pending.Resume.TrySetResult();
            using var result = await response;
            Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
            Assert.Null(result.Content.Headers.ContentDisposition);
        }
        finally
        {
            pending.Resume.TrySetResult();
            await app.StopAsync();
        }
    }

    private sealed class PendingMedia(IGalleryCatalog catalog, string path) : IMediaService
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<MediaResponse> OpenAsync(string id, string mode, bool prefetch, CancellationToken ct, bool publicOnly = false)
        {
            var item = catalog.Get(id, publicOnly);
            Entered.SetResult();
            await Resume.Task.WaitAsync(ct);
            return new(path, item.Name);
        }
        public Task<string> GetThumbnailAsync(MediaItem item, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<byte[]>> GetTagFramesAsync(MediaItem item, CancellationToken ct) => throw new NotSupportedException();
        public Task<MediaStatus> GetStatusAsync(CancellationToken ct) => throw new NotSupportedException();
        public VideoPreparation StartVideoPreparation(string scope) => throw new NotSupportedException();
        public void StopVideoPreparation() => throw new NotSupportedException();
    }

    private sealed class TestDirectory : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("gallery-login-");
        public string Path => directory.FullName;
        public void Dispose() => directory.Delete(true);
    }
}
