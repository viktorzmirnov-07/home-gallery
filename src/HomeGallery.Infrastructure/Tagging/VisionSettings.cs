using System.Net;
using System.Text.Json;
using HomeGallery.Application;
using Microsoft.AspNetCore.DataProtection;

namespace HomeGallery.Infrastructure.Tagging;

public sealed record ProviderView(string Id, string Label, string Model, bool HasKey, bool Cloud, bool Available);
public sealed record VisionSettingsView(string Provider, IReadOnlyList<ProviderView> Providers, string OllamaUrl);
public sealed class VisionSettingsUpdate
{
    public required string Provider { get; init; }
    public string? Model { get; init; }
    public string? ApiKey { get; init; }
    public bool ClearKey { get; init; }
    public string? OllamaUrl { get; init; }
}
internal sealed class VisionTarget(string provider, string model, Uri ollama, string? key)
{
    public string Provider { get; } = provider;
    public string Model { get; } = model;
    public Uri Ollama { get; } = ollama;
    public string? Key { get; } = key;
    public bool Cloud => Provider is not ("ollama" or "comfy");

    public void ValidateScope(string scope)
    {
        if (scope is not ("sfw" or "nsfw")) throw new ArgumentException("Unknown tagging scope.");
        if (Cloud && scope != "sfw") throw new InvalidOperationException("NSFW tagging requires a local vision model.");
    }
}

public sealed class VisionSettings
{
    private sealed record Profile(string Model, string? ProtectedKey);
    private sealed record Saved(string Provider, string OllamaUrl, Dictionary<string, Profile> Profiles);
    private sealed record Definition(string Id, string Label, string Model, bool Cloud = true);
    private static readonly Definition[] Providers =
    [
        new("ollama", "Local Ollama", "", false),
        new("openai", "OpenAI", "gpt-5.4-mini"),
        new("anthropic", "Anthropic Claude", "claude-haiku-5-5"),
        new("xai", "xAI Grok", "grok-4.7"),
        new("google", "Google Gemini", "gemini-3.8-flash"),
        new("comfy", "Local ComfyUI", "", false)
    ];
    private readonly object gate = new();
    private readonly TaggerOptions options;
    private readonly IDataProtector protector;
    private readonly string file;
    private Saved current;

    public VisionSettings(GalleryPaths paths, TaggerOptions options, IDataProtectionProvider protection)
    {
        this.options = options;
        file = Path.Combine(paths.State, "vision-settings.json");
        protector = protection.CreateProtector("HomeGallery.VisionKeys.v1");
        current = File.Exists(file)
            ? JsonSerializer.Deserialize<Saved>(File.ReadAllBytes(file)) ?? throw new InvalidDataException("Invalid vision settings.")
            : new(options.Enabled ? "comfy" : "ollama", options.Ollama.GetLeftPart(UriPartial.Authority), []);
    }

    public VisionSettingsView Read()
    {
        lock (gate)
            return new(current.Provider, Providers.Select(def =>
            {
                var profile = ProfileFor(def);
                return new ProviderView(def.Id, def.Label, profile.Model, profile.ProtectedKey != null, def.Cloud,
                    def.Id != "comfy" || options.Enabled);
            }).ToArray(), current.OllamaUrl);
    }

    public VisionSettingsView Update(VisionSettingsUpdate update)
    {
        lock (gate)
        {
            var def = DefinitionFor(update.Provider);
            if (def.Id == "comfy" && !options.Enabled) throw new ArgumentException("ComfyUI is not configured.");
            var profile = ProfileFor(def);
            var model = update.Model?.Trim() ?? profile.Model;
            if (def.Id == "comfy") model = options.Encoder;
            if (model.Length > 200 || model.Any(ch => char.IsControl(ch) || char.IsWhiteSpace(ch)))
                throw new ArgumentException("Enter a valid model ID.");
            if (def.Id == "ollama" && ProviderVisionClient.HasCloudName(model))
                throw new ArgumentException("Choose a locally installed Ollama model.");
            var ollama = ValidateOllamaUrl(update.OllamaUrl ?? current.OllamaUrl);
            var key = update.ApiKey?.Trim();
            if (key?.Length > 4096 || key?.Any(ch => char.IsControl(ch) || char.IsWhiteSpace(ch)) == true)
                throw new ArgumentException("Invalid provider API key.");
            if (!string.IsNullOrEmpty(key) && (!def.Cloud || update.ClearKey))
                throw new ArgumentException("Choose a cloud provider to save an API key.");
            var protectedKey = update.ClearKey ? null : profile.ProtectedKey;
            if (!string.IsNullOrEmpty(key)) protectedKey = protector.Protect(key);
            var profiles = new Dictionary<string, Profile>(current.Profiles) { [def.Id] = new(model, protectedKey) };
            var next = new Saved(def.Id, ollama.GetLeftPart(UriPartial.Authority), profiles);
            var temp = file + ".tmp";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(next));
            File.Move(temp, file, overwrite: true);
            current = next;
            return Read();
        }
    }

    internal VisionTarget Capture(string? expectedProvider, string? expectedModel)
    {
        lock (gate)
        {
            var def = DefinitionFor(current.Provider);
            var profile = ProfileFor(def);
            if (def.Cloud || expectedProvider is not null || expectedModel is not null)
            {
                if (expectedProvider != def.Id || expectedModel != profile.Model)
                    throw new InvalidOperationException("The tagging provider or model changed. Review the destination and start again.");
            }
            if (string.IsNullOrEmpty(profile.Model) || (def.Cloud && profile.ProtectedKey == null) || (def.Id == "comfy" && !options.Enabled))
                throw new InvalidOperationException("Configure the vision model and credentials in Settings.");
            return ToTarget(def, profile);
        }
    }

    internal VisionTarget CaptureOpenAiProfile()
    {
        lock (gate)
        {
            var def = DefinitionFor("openai");
            return ToTarget(def, ProfileFor(def));
        }
    }

    private VisionTarget ToTarget(Definition def, Profile profile) =>
        new(def.Id, profile.Model, ValidateOllamaUrl(current.OllamaUrl),
            profile.ProtectedKey == null ? null : protector.Unprotect(profile.ProtectedKey));

    internal static Uri ValidateOllamaUrl(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")
            || !uri.IsLoopback || (!IPAddress.TryParse(uri.DnsSafeHost, out _) && uri.DnsSafeHost != "localhost")
            || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.AbsolutePath != "/")
            throw new ArgumentException("Use an Ollama HTTP or HTTPS loopback address and port on this PC.");
        return uri;
    }
    private static Definition DefinitionFor(string id) => Providers.FirstOrDefault(def => def.Id == id)
        ?? throw new ArgumentException("Unknown vision provider.");
    private Profile ProfileFor(Definition def) => current.Profiles.GetValueOrDefault(def.Id)
        ?? new(def.Id == "comfy" ? options.Encoder : def.Model, null);
}
