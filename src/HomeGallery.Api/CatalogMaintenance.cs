using System.Text.Json;
using HomeGallery.Application;
using HomeGallery.Infrastructure.Catalog;

namespace HomeGallery.Api;

public static class CatalogMaintenance
{
    public static async Task<int> RunAsync(IServiceProvider services, string[] args, CancellationToken cancellationToken)
    {
        var cleanup = new ExactCleanup(services.GetRequiredService<SqliteGalleryCatalog>(), services.GetRequiredService<GalleryPaths>());
        if (args is ["deduplicate", "--restore", var journal])
        {
            Console.WriteLine(JsonSerializer.Serialize(new { restored = cleanup.Restore(journal, cancellationToken) }));
            return 0;
        }
        if (args is not (["deduplicate"] or ["deduplicate", "--execute"]))
        {
            Console.Error.WriteLine("Usage: deduplicate [--execute | --restore JOURNAL]");
            return 2;
        }
        var result = await cleanup.RunAsync(args.Length == 2, cancellationToken);
        Console.WriteLine(JsonSerializer.Serialize(new { result.FilesScanned, groups = result.Plan.Length, result.Bytes, result.Removed, result.Skipped, result.ReportPath, result.JournalPath }));
        return result.Skipped > 0 ? 1 : 0;
    }
}
