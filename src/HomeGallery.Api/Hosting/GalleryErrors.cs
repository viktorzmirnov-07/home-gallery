namespace HomeGallery.Api.Hosting;

internal static class GalleryErrors
{
    public static void UseGalleryErrors(this WebApplication app) => app.Use(async (context, next) =>
    {
        try { await next(context); }
        catch (Exception ex) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
        {
            var code = ex switch
            {
                BadHttpRequestException bad => bad.StatusCode,
                KeyNotFoundException or FileNotFoundException or DirectoryNotFoundException => 404,
                ArgumentException or InvalidDataException => 400,
                InvalidOperationException or IOException => 409,
                _ => 500
            };
            if (code == 500) app.Logger.LogError(ex, "Gallery request failed.");
            context.Response.StatusCode = code;
            await context.Response.WriteAsJsonAsync(new { error = code == 500 ? "Gallery request failed." : ex.Message });
        }
    });
}
