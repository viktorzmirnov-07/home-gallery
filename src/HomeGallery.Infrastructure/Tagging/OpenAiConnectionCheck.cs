using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace HomeGallery.Infrastructure.Tagging;

public sealed record VisionConnectionResult(string Status, string Model, string Message);

public sealed class OpenAiConnectionCheck(VisionSettings settings, IHttpClientFactory clients)
{
    public async Task<VisionConnectionResult> TestAsync(CancellationToken ct)
    {
        VisionTarget target;
        try
        {
            target = settings.CaptureOpenAiProfile();
        }
        catch (CryptographicException)
        {
            var model = settings.Read().Providers.Single(provider => provider.Id == "openai").Model;
            return new("unconfigured", model, "The saved OpenAI key could not be opened. Enter and save it again.");
        }
        var modelId = target.Model;
        if (string.IsNullOrWhiteSpace(target.Key) || string.IsNullOrWhiteSpace(modelId))
            return new("unconfigured", modelId, "Save an OpenAI API key and model in Settings first.");
        if (modelId is "." or "..")
            return new("model_unavailable", modelId, "Choose a valid OpenAI model ID and save it.");

        using var client = clients.CreateClient(ProviderVisionClient.CloudClient);
        client.Timeout = TimeSpan.FromSeconds(10);
        var uri = new Uri($"https://api.openai.com/v1/models/{Uri.EscapeDataString(modelId)}");
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", target.Key);
        try
        {
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => new("invalid_key", modelId, "OpenAI rejected the saved API key. Check or replace it in Settings."),
                    HttpStatusCode.Forbidden => new("restricted", modelId, "OpenAI denied this model lookup. Check the key’s model-read permission and project access."),
                    HttpStatusCode.NotFound => new("model_unavailable", modelId, "OpenAI could not find this model for your project. Check the model ID and your project’s model access."),
                    HttpStatusCode.TooManyRequests => new("rate_limited", modelId, "OpenAI reported a rate or quota limit. Check your API limits and billing, then try again."),
                    _ => new("unavailable", modelId, "OpenAI could not complete the model lookup. Try again later.")
                };
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
            if (json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(id.GetString()))
                return new("connected", modelId, "OpenAI accepted the saved key and found the selected model.");
            return new("unavailable", modelId, "OpenAI returned an unexpected model response. Try again later.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new("unavailable", modelId, "OpenAI took too long to respond. Try again.");
        }
        catch (HttpRequestException)
        {
            return new("unavailable", modelId, "Could not reach OpenAI. Check your connection and try again.");
        }
        catch (JsonException)
        {
            return new("unavailable", modelId, "OpenAI returned an unexpected model response. Try again later.");
        }
    }
}
