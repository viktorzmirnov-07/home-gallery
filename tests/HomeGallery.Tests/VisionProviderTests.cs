using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using HomeGallery.Application;
using HomeGallery.Application.Media;
using HomeGallery.Domain;
using HomeGallery.Infrastructure.Catalog;
using HomeGallery.Infrastructure.Tagging;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace HomeGallery.Tests;

public sealed class VisionProviderTests
{
    private static readonly Uri Ollama = new("http://127.0.0.1:11434/");

    [Theory]
    [InlineData("openai", "https://api.openai.com/v1/responses")]
    [InlineData("xai", "https://api.x.ai/v1/responses")]
    [InlineData("anthropic", "https://api.anthropic.com/v1/messages")]
    [InlineData("google", "https://generativelanguage.googleapis.com/v1beta/models/example:generateContent")]
    [InlineData("ollama", "http://127.0.0.1:11434/api/chat")]
    public async Task Vision_adapters_send_JPEG_and_read_only_final_answer(string provider, string expectedUri)
    {
        var output = """{"tags":[{"name":"landscape","confidence":0.96}]}""";
        var uploads = 0;
        var transport = new FakeTransport(async request =>
        {
            var json = await request.Content!.ReadFromJsonAsync<JsonNode>();
            Assert.NotNull(json);
            if (request.RequestUri!.AbsolutePath == "/api/show")
                return Ok(new { capabilities = new[] { "vision" }, model_info = new { architecture = "fixture" } });
            uploads++;
            Assert.Equal(expectedUri, request.RequestUri!.AbsoluteUri);
            Assert.DoesNotContain("secret-fixture", request.RequestUri.Query);
            switch (provider)
            {
                case "ollama":
                    Assert.DoesNotContain(request.Headers, h => h.Key.Contains("key", StringComparison.OrdinalIgnoreCase));
                    Assert.Equal("AQID", (string?)json["messages"]![0]!["images"]![0]);
                    return Ok(new { message = new { thinking = "invisible", content = output } });
                case "google":
                    Assert.Equal("secret-fixture", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
                    Assert.Equal("AQID", (string?)json["contents"]![0]!["parts"]![0]!["inlineData"]!["data"]);
                    return Ok(new
                    {
                        candidates = new[] { new { content = new { parts = new object[] {
                        new { thought = true, text = "invisible" }, new { text = output }
                    } } } }
                    });
                case "anthropic":
                    Assert.Equal("secret-fixture", Assert.Single(request.Headers.GetValues("x-api-key")));
                    Assert.Equal("2023-06-01", Assert.Single(request.Headers.GetValues("anthropic-version")));
                    Assert.Equal("AQID", (string?)json["messages"]![0]!["content"]![0]!["source"]!["data"]);
                    return Ok(new { content = new object[] { new { type = "thinking", thinking = "invisible" }, new { type = "text", text = output } } });
                default:
                    Assert.Equal("Bearer secret-fixture", request.Headers.Authorization!.ToString());
                    Assert.False((bool)json["store"]!);
                    Assert.Equal("data:image/jpeg;base64,AQID", (string?)json["input"]![0]!["content"]![0]!["image_url"]);
                    return Ok(new { output = new object[] { new { type = "reasoning" }, new { type = "message", content = new[] { new { type = "output_text", text = output } } } } });
            }
        });
        var client = new ProviderVisionClient(transport, new());
        var tags = await client.ClassifyAsync(new VisionTarget(provider, "example", Ollama, provider == "ollama" ? null : "secret-fixture"),
            [1, 2, 3], "sfw", default);
        Assert.Equal(["landscape"], tags);
        Assert.Equal(1, uploads);
    }

    [Fact]
    public async Task Ollama_list_and_inference_exclude_hosted_aliases_and_nonvisual_models()
    {
        var transport = new FakeTransport(async request =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/tags")
                return Ok(new { models = new[] { "local", "remote-alias", "large:cloud", "text" }.Select(name => new { name }) });
            Assert.Equal("/api/show", request.RequestUri.AbsolutePath);
            var data = await request.Content!.ReadFromJsonAsync<JsonNode>();
            var model = (string?)data!["model"];
            Assert.NotEqual("large:cloud", model);
            return Ok(new
            {
                capabilities = new[] { model == "text" ? "completion" : "vision" },
                model_info = new { architecture = "fixture" },
                remote_model = model == "remote-alias" ? "hosted" : ""
            });
        });
        var client = new ProviderVisionClient(transport, new());
        Assert.Equal(["local"], await client.ListModelsAsync(Ollama, default));
        foreach (var name in new[] { "remote-alias", "large:cloud", "text" })
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.ClassifyAsync(new VisionTarget("ollama", name, Ollama, null), [1], "nsfw", default));
    }

    [Theory]
    [InlineData("openai")]
    [InlineData("anthropic")]
    [InlineData("google")]
    [InlineData("xai")]
    public async Task Private_section_never_reaches_a_cloud_transport(string provider)
    {
        var requests = 0;
        var transport = new FakeTransport(_ =>
        {
            requests++;
            return Task.FromResult(Ok(new { }));
        });
        var client = new ProviderVisionClient(transport, new());
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ClassifyAsync(
            new VisionTarget(provider, "example", Ollama, "test-key"), [1, 2], "nsfw", default));
        Assert.Equal(0, requests);
    }

    [Theory]
    [InlineData(200, "{\"id\":\"canonical-model\"}", "connected")]
    [InlineData(200, "{}", "unavailable")]
    [InlineData(200, "{\"id\":42}", "unavailable")]
    [InlineData(200, "not-json", "unavailable")]
    [InlineData(302, "", "unavailable")]
    [InlineData(401, "secret upstream message", "invalid_key")]
    [InlineData(403, "", "restricted")]
    [InlineData(404, "", "model_unavailable")]
    [InlineData(429, "", "rate_limited")]
    [InlineData(503, "", "unavailable")]
    public async Task OpenAI_check_reads_only_the_saved_OpenAI_model(int code, string body, string expectedStatus)
    {
        var folder = Directory.CreateTempSubdirectory("gallery-connection-test-");
        try
        {
            const string model = "test/alias?";
            var settings = new VisionSettings(new(folder.FullName, folder.FullName), new(), new EphemeralDataProtectionProvider());
            settings.Update(new() { Provider = "openai", Model = model, ApiKey = "fixture-key" });
            settings.Update(new() { Provider = "google", Model = "other-model", ApiKey = "other-key" });
            var calls = 0;
            var transport = new FakeTransport(request =>
            {
                calls++;
                Assert.Equal(HttpMethod.Get, request.Method);
                Assert.Null(request.Content);
                Assert.Equal("https://api.openai.com/v1/models/test%2Falias%3F", request.RequestUri!.AbsoluteUri);
                Assert.Equal("Bearer fixture-key", request.Headers.Authorization!.ToString());
                return Task.FromResult(new HttpResponseMessage((HttpStatusCode)code) { Content = new StringContent(body) });
            });

            var result = await new OpenAiConnectionCheck(settings, transport).TestAsync(default);

            Assert.Equal(1, calls);
            Assert.Equal(expectedStatus, result.Status);
            Assert.Equal(model, result.Model);
            Assert.DoesNotContain("fixture-key", JsonSerializer.Serialize(result));
            Assert.DoesNotContain("secret upstream message", result.Message);
            Assert.Equal("google", settings.Read().Provider);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task OpenAI_check_handles_missing_credentials_and_network_failure()
    {
        var folder = Directory.CreateTempSubdirectory("gallery-connection-test-");
        try
        {
            var settings = new VisionSettings(new(folder.FullName, folder.FullName), new(), new EphemeralDataProtectionProvider());
            var requests = 0;
            var transport = new FakeTransport(_ =>
            {
                requests++;
                throw new HttpRequestException("private upstream error");
            });
            var check = new OpenAiConnectionCheck(settings, transport);
            Assert.Equal("unconfigured", (await check.TestAsync(default)).Status);
            Assert.Equal(0, requests);
            settings.Update(new() { Provider = "openai", Model = "fixture", ApiKey = "fixture-key" });
            var result = await check.TestAsync(default);
            Assert.Equal("unavailable", result.Status);
            Assert.DoesNotContain("private upstream error", result.Message);
            Assert.Equal(1, requests);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Provider_configuration_survives_restart_and_keeps_secrets_private()
    {
        var directory = Directory.CreateTempSubdirectory("vision-settings-test-");
        try
        {
            var paths = new GalleryPaths(directory.FullName, directory.FullName);
            var protection = new EphemeralDataProtectionProvider();
            var settings = new VisionSettings(paths, new(), protection);
            settings.Update(new VisionSettingsUpdate { Provider = "openai", Model = "first", ApiKey = "private-fixture-key" });
            var previous = settings.Capture("openai", "first");
            settings.Update(new VisionSettingsUpdate { Provider = "google", Model = "second", ApiKey = "other-fixture-key" });
            Assert.Equal("openai", previous.Provider);
            Assert.Equal("private-fixture-key", previous.Key);
            Assert.Throws<InvalidOperationException>(() => settings.Capture("openai", "first"));
            Assert.Throws<InvalidOperationException>(() => settings.Capture(null, null));
            var reopened = new VisionSettings(paths, new(), protection);
            var snapshot = reopened.Read();
            Assert.Equal("google", snapshot.Provider);
            Assert.True(snapshot.Providers.Single(x => x.Id == "openai").HasKey);
            Assert.DoesNotContain("fixture-key", JsonSerializer.Serialize(snapshot));
            Assert.DoesNotContain("fixture-key", File.ReadAllText(Path.Combine(directory.FullName, "vision-settings.json")));
            reopened.Update(new VisionSettingsUpdate { Provider = "openai" });
            Assert.Equal("private-fixture-key", reopened.Capture("openai", "first").Key);
            reopened.Update(new VisionSettingsUpdate { Provider = "openai", ClearKey = true });
            Assert.Throws<InvalidOperationException>(() => reopened.Capture("openai", "first"));
            Assert.Throws<ArgumentException>(() => reopened.Update(new VisionSettingsUpdate { Provider = "ollama", OllamaUrl = "https://example.com" }));
        }
        finally { directory.Delete(true); }
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task A_cloud_job_stops_after_one_credential_or_quota_failure(HttpStatusCode status)
    {
        var folder = Directory.CreateTempSubdirectory("gallery-tag-job-");
        try
        {
            var paths = new GalleryPaths(Path.Combine(folder.FullName, "media"), Path.Combine(folder.FullName, "state"));
            var source = Directory.CreateDirectory(Path.Combine(paths.Root, "sfw"));
            File.WriteAllBytes(Path.Combine(source.FullName, "first.jpg"), [1]);
            File.WriteAllBytes(Path.Combine(source.FullName, "second.jpg"), [2]);
            using var catalog = new SqliteGalleryCatalog(paths);
            catalog.Scan(default);
            var options = new TaggerOptions();
            var settings = new VisionSettings(paths, options, new EphemeralDataProtectionProvider());
            settings.Update(new() { Provider = "openai", ApiKey = "fake-key", Model = "test" });
            int requests = 0;
            var fake = new FakeTransport(_ =>
            {
                requests++;
                return Task.FromResult(new HttpResponseMessage(status));
            });
            using var unusedComfy = fake.CreateClient("comfy");
            var job = new TaggingService(catalog, new SyntheticFrames(), options,
                new VisionClient(unusedComfy, options), settings, new ProviderVisionClient(fake, options), NullLogger<TaggingService>.Instance);
            var localOnly = catalog.SaveSection(null, new("Work"));
            Assert.Throws<InvalidOperationException>(() => job.Start(localOnly.Id, false, "openai", "test"));
            Assert.Throws<InvalidOperationException>(() => job.Start("nsfw", false, "openai", "test"));
            Assert.False(job.Status.Active);
            Assert.Equal(0, requests);
            job.Start("sfw", false, "openai", "test");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            while (job.Status.Active) await Task.Delay(10, timeout.Token);
            Assert.Equal(2, job.Status.Total);
            Assert.Equal(1, requests);
            Assert.Equal(1, job.Status.Failed);
            Assert.Equal(0, job.Status.Done);
            Assert.Contains(((int)status).ToString(), job.Status.LastError);
            Assert.DoesNotContain("fake-key", job.Status.LastError!);
            await job.StopAsync(timeout.Token);
        }
        finally { folder.Delete(true); }
    }

    private sealed class SyntheticFrames : IMediaService
    {
        public Task<IReadOnlyList<byte[]>> GetTagFramesAsync(MediaItem item, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<byte[]>>([[1, 2, 3]]);
        public Task<MediaResponse> OpenAsync(string id, string mode, bool prefetch, CancellationToken ct, bool publicOnly = false) => throw new NotSupportedException();
        public Task<string> GetThumbnailAsync(MediaItem item, CancellationToken ct) => throw new NotSupportedException();
        public Task<MediaStatus> GetStatusAsync(CancellationToken ct) => throw new NotSupportedException();
        public VideoPreparation StartVideoPreparation(string scope) => throw new NotSupportedException();
        public void StopVideoPreparation() => throw new NotSupportedException();
    }

    private static HttpResponseMessage Ok(object payload) => new(HttpStatusCode.OK) { Content = JsonContent.Create(payload) };

    private sealed class FakeTransport(Func<HttpRequestMessage, Task<HttpResponseMessage>> run) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => run(request);
    }
}
