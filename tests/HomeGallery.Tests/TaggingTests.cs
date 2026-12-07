using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeGallery.Infrastructure.Tagging;

namespace HomeGallery.Tests;

public class TaggingTests
{
    [Fact]
    public void Confidence_and_scope_control_accepted_labels()
    {
        var text = """{"tags":["Blue Sky",{"name":"coast","confidence":0.9},{"name":"guess","confidence":0.4}]}""";
        Assert.Equal(["blue_sky", "coast"], Classification.Parse(text, null).Order());
        Assert.Equal(["coast"], Classification.Parse(text, new HashSet<string> { "coast" }));
        Assert.Throws<InvalidDataException>(() => Classification.Parse("""{"tags":null}""", null));
        Assert.Throws<InvalidDataException>(() => Classification.Parse(JsonSerializer.Serialize(new { tags = new string[21] }), null));
    }

    [Fact]
    public async Task Local_vision_uses_the_selected_scopes_current_instructions_and_lease()
    {
        var folder = Directory.CreateTempSubdirectory("home-gallery-vision-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "nsfw-tagger.txt"), "Use only allowed labels.");
            File.WriteAllText(Path.Combine(folder.FullName, "nsfw-allowed-tags.txt"), "landscape\n");
            var handler = new FakeVision();
            using var http = new HttpClient(handler);
            var vision = new VisionClient(http, new TaggerOptions { InstructionsDirectory = folder.FullName, Encoder = "fixture" });
            Assert.Equal((false, false), await vision.QueueAsync(default));
            await vision.FreeModelMemoryAsync(default);
            var found = await vision.ClassifyAsync([1, 2, 3], "nsfw", "test-lease", default);
            Assert.Equal(["landscape"], found);
            Assert.Equal(1, handler.Unloads);
            Assert.Equal(2, handler.LeasedPosts);
        }
        finally { folder.Delete(recursive: true); }
    }

    private sealed class FakeVision : HttpMessageHandler
    {
        public int Unloads { get; private set; }
        public int LeasedPosts { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            object body;
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/queue":
                    body = new { queue_running = Array.Empty<object>(), queue_pending = Array.Empty<object>() };
                    break;
                case "/api/ps":
                    body = new { models = new[] { new { name = "fixture" } } };
                    break;
                case "/api/generate":
                    var unload = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                    Assert.Equal(0, unload.GetProperty("keep_alive").GetInt32());
                    Unloads++;
                    body = new { };
                    break;
                case "/upload/image":
                    Assert.Equal("test-lease", Assert.Single(request.Headers.GetValues("X-Bridge-Resource-Lease")));
                    LeasedPosts++;
                    body = new { name = "frame.jpg", subfolder = "test" };
                    break;
                case "/prompt":
                    Assert.Equal("test-lease", Assert.Single(request.Headers.GetValues("X-Bridge-Resource-Lease")));
                    LeasedPosts++;
                    var payload = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                    Assert.Equal(VisionClient.ClientId, payload.GetProperty("client_id").GetString());
                    var inputs = payload.GetProperty("prompt").GetProperty("1").GetProperty("inputs");
                    Assert.Contains("Use only allowed labels.", inputs.GetProperty("prompt").GetString());
                    Assert.Contains("Allowed tags: landscape", inputs.GetProperty("prompt").GetString());
                    body = new { prompt_id = "fixture-job" };
                    break;
                case "/history/fixture-job":
                    body = JsonSerializer.Deserialize<JsonElement>("""{"fixture-job":{"status":{"completed":true,"status_str":"success"},"outputs":{"11":{"text":["{\"tags\":[\"landscape\",\"other\"]}"]}}}}""");
                    break;
                default: throw new InvalidOperationException("Unexpected model API request.");
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
        }
    }
}
