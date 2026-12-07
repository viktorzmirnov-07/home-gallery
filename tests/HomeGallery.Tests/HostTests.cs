using System.Net;
using HomeGallery.Api.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace HomeGallery.Tests;

public class HostTests
{
    [Theory]
    [InlineData("GET", "localhost:18150", "127.0.0.1", "fixture", "", true)]
    [InlineData("GET", "localhost:18150", "127.0.0.1", "", "", true)]
    [InlineData("GET", "localhost:18150", "192.0.2.1", "fixture", "", false)]
    [InlineData("GET", "example.invalid:18150", "127.0.0.1", "fixture", "", false)]
    [InlineData("POST", "127.0.0.1:18150", "127.0.0.1", "fixture", "http://localhost:9000", false)]
    [InlineData("POST", "127.0.0.1:18150", "127.0.0.1", "fixture", "http://127.0.0.1:18150", true)]
    public async Task Managed_mode_checks_the_source_and_origin(string method, string host, string clientIp,
        string key, string origin, bool authorized)
    {
        var folder = Directory.CreateTempSubdirectory("gallery-host-test-");
        try
        {
            var keyPath = Path.Combine(folder.FullName, "test-key");
            File.WriteAllText(keyPath, "fixture");
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Gallery:Mode"] = "Managed",
                ["Gallery:Port"] = "18150",
                ["Gallery:HubKeyPath"] = keyPath,
                ["Gallery:Root"] = folder.FullName,
                ["Gallery:State"] = Path.Combine(folder.FullName, "state")
            }).Build();
            var access = new GalleryHost(configuration);
            var context = new DefaultHttpContext();
            context.Request.Method = method;
            context.Request.Host = new HostString(host);
            context.Connection.LocalIpAddress = IPAddress.Loopback;
            context.Connection.LocalPort = 18150;
            context.Connection.RemoteIpAddress = IPAddress.Parse(clientIp);
            context.Request.Headers["X-Hub-Internal-Key"] = key;
            context.Request.Headers.Origin = origin;
            var visited = false;
            await access.AuthenticateAsync(context, _ => { visited = true; return Task.CompletedTask; });
            Assert.Equal(authorized, visited);
            Assert.Equal(authorized ? 200 : 403, context.Response.StatusCode);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void Existing_managed_library_can_start_with_its_initial_drive_disconnected()
    {
        var folder = Directory.CreateTempSubdirectory("gallery-disconnected-host-");
        try
        {
            var keyPath = Path.Combine(folder.FullName, "test-key");
            File.WriteAllText(keyPath, "fixture");
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Gallery:Mode"] = "Managed",
                ["Gallery:HubKeyPath"] = keyPath,
                ["Gallery:Root"] = Path.Combine(folder.FullName, "offline"),
                ["Gallery:State"] = folder.FullName
            }).Build();
            Assert.Throws<DirectoryNotFoundException>(() => new GalleryHost(config));
            File.WriteAllBytes(Path.Combine(folder.FullName, "library.sqlite"), []);
            Assert.False(new GalleryHost(config).IsDemo);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Demo_mode_requires_an_explicit_demo_marker()
    {
        var folder = Directory.CreateTempSubdirectory("gallery-marker-test-");
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Gallery:Root"] = folder.FullName,
                ["Gallery:Mode"] = "Demo"
            }).Build();
            Assert.Throws<InvalidDataException>(() => new GalleryHost(configuration));
        }
        finally { folder.Delete(); }
    }
}
