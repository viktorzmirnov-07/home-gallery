using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HomeGallery.Infrastructure.Tagging;

public sealed class VisionClient(HttpClient http, TaggerOptions options)
{
    public const string ClientId = "home-gallery-tagger";

    private async Task<JsonNode> GetAsync(Uri baseUrl, string path, CancellationToken ct)
        => await http.GetFromJsonAsync<JsonNode>(new Uri(baseUrl, path), ct) ?? throw new InvalidDataException("Empty model service response.");

    public async Task<(bool Busy, bool OwnJob)> QueueAsync(CancellationToken ct)
    {
        var data = await GetAsync(options.Comfy, "/queue", ct);
        var running = data["queue_running"] as JsonArray ?? throw new InvalidDataException("Missing running queue.");
        var pending = data["queue_pending"] as JsonArray ?? throw new InvalidDataException("Missing pending queue.");
        return (running.Count + pending.Count > 0,
            running.Concat(pending).Any(item => item?.ToJsonString().Contains(ClientId, StringComparison.Ordinal) == true));
    }

    public async Task FreeModelMemoryAsync(CancellationToken ct)
    {
        var loaded = await GetAsync(options.Ollama, "/api/ps", ct);
        foreach (var instance in loaded["models"]?.AsArray() ?? [])
        {
            var name = (string?)instance?["name"];
            if (string.IsNullOrWhiteSpace(name)) continue;
            using var response = await http.PostAsJsonAsync(new Uri(options.Ollama, "/api/generate"),
                new { model = name, keep_alive = 0 }, ct);
            response.EnsureSuccessStatusCode();
        }
    }

    public async Task<IReadOnlySet<string>> ClassifyAsync(byte[] frame, string scope, string token, CancellationToken ct)
    {
        if (scope is not ("sfw" or "nsfw")) throw new ArgumentException("Unknown tagging scope.");
        var instructions = await File.ReadAllTextAsync(Path.Combine(options.InstructionsDirectory, scope + "-tagger.txt"), ct);
        HashSet<string>? allowed = null;
        if (scope == "nsfw")
        {
            var lines = await File.ReadAllLinesAsync(Path.Combine(options.InstructionsDirectory, "nsfw-allowed-tags.txt"), ct);
            allowed = lines.Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')).ToHashSet(StringComparer.Ordinal);
            instructions += "\nAllowed tags: " + string.Join(", ", allowed.Order(StringComparer.Ordinal));
        }

        using var form = new MultipartFormDataContent();
        var photo = new ByteArrayContent(frame);
        photo.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(photo, "image", "home-gallery-" + Convert.ToHexStringLower(SHA256.HashData(frame)) + ".jpg");
        form.Add(new StringContent(ClientId), "subfolder");
        form.Add(new StringContent("true"), "overwrite");
        var uploaded = await PostAsync("/upload/image", form, token, ct);
        var file = (string?)uploaded["name"] ?? throw new InvalidDataException("Missing uploaded filename.");
        if ((string?)uploaded["subfolder"] is { Length: > 0 } folder) file = folder + "/" + file;

        var generation = new Dictionary<string, object>
        {
            ["clip"] = new object[] { "3", 0 },
            ["image"] = new object[] { "43", 0 },
            ["prompt"] = instructions,
            ["max_length"] = 600,
            ["sampling_mode"] = "off",
            ["sampling_mode.temperature"] = .1,
            ["sampling_mode.top_k"] = 64,
            ["sampling_mode.top_p"] = .95,
            ["sampling_mode.min_p"] = .05,
            ["sampling_mode.repetition_penalty"] = 1.05,
            ["sampling_mode.seed"] = 42,
            ["thinking"] = false,
            ["use_default_template"] = true
        };
        var graph = new Dictionary<string, object>
        {
            ["3"] = new { class_type = "CLIPLoader", inputs = new { clip_name = options.Encoder, type = "krea2", device = "default" } },
            ["43"] = new { class_type = "LoadImage", inputs = new { image = file } },
            ["1"] = new { class_type = "TextGenerate", inputs = generation },
            ["11"] = new { class_type = "PreviewAny", inputs = new { source = new object[] { "1", 0 } } }
        };
        using var prompt = JsonContent.Create(new { prompt = graph, client_id = ClientId });
        var submitted = await PostAsync("/prompt", prompt, token, ct);
        var id = (string?)submitted["prompt_id"] ?? throw new InvalidDataException("Missing job ID.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        while (true)
        {
            var history = await GetAsync(options.Comfy, "/history/" + Uri.EscapeDataString(id), timeout.Token);
            var entry = history[id];
            if ((string?)entry?["status"]?["status_str"] == "error") throw new InvalidDataException("ComfyUI could not classify this frame.");
            if ((bool?)entry?["status"]?["completed"] == true)
                return Classification.Parse((string?)entry["outputs"]?["11"]?["text"]?[0] ?? "", allowed);
            await Task.Delay(1000, timeout.Token);
        }
    }

    private async Task<JsonNode> PostAsync(string path, HttpContent body, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(options.Comfy, path)) { Content = body };
        request.Headers.Add("X-Bridge-Resource-Lease", token);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonNode>(ct) ?? throw new InvalidDataException("Empty model service response.");
    }
}
