using HomeGallery.Application;
using HomeGallery.Infrastructure.Tagging;
using Microsoft.AspNetCore.DataProtection;

namespace HomeGallery.Api.Endpoints;

public static class VisionEndpoints
{
    public static IServiceCollection AddVisionTagging(this IServiceCollection services, TaggerOptions options, GalleryPaths paths)
    {
        var protection = services.AddDataProtection().SetApplicationName("HomeGallery.Vision")
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(paths.State, "vision-keys")));
        if (OperatingSystem.IsWindows()) protection.ProtectKeysWithDpapi();
        services.AddSingleton(options);
        services.AddSingleton<VisionSettings>();
        services.AddHttpClient<VisionClient>(client => client.Timeout = TimeSpan.FromMinutes(2))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false });
        foreach (var name in new[] { "Gallery.CloudVision", "Gallery.LocalVision" })
        {
            services.AddHttpClient(name, client =>
            {
                client.Timeout = TimeSpan.FromMinutes(10);
                client.MaxResponseContentBufferSize = 8 * 1024 * 1024;
            }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseProxy = name == "Gallery.CloudVision"
            });
        }
        services.AddSingleton<ProviderVisionClient>();
        services.AddSingleton<OpenAiConnectionCheck>();
        services.AddSingleton<TaggingService>();
        services.AddHostedService(sp => sp.GetRequiredService<TaggingService>());
        return services;
    }

    public static IEndpointRouteBuilder MapVisionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/settings/vision", (VisionSettings settings) => settings.Read());
        endpoints.MapPut("/api/settings/vision", (VisionSettingsUpdate update, VisionSettings settings) => settings.Update(update));
        endpoints.MapPost("/api/settings/vision/openai/test", (OpenAiConnectionCheck check, CancellationToken ct) => check.TestAsync(ct));
        endpoints.MapGet("/api/settings/vision/ollama/models", async (VisionSettings settings, ProviderVisionClient client, CancellationToken ct) =>
        {
            try
            {
                var models = await client.ListModelsAsync(new Uri(settings.Read().OllamaUrl), ct);
                return Results.Ok(new { models });
            }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                return Results.Json(new { error = "Could not reach the configured Ollama service. Check its address and restart Ollama if needed." }, statusCode: 502);
            }
        });
        return endpoints;
    }
}
