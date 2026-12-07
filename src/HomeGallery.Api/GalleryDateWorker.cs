using System.Threading.Channels;
using HomeGallery.Infrastructure.Catalog;

namespace HomeGallery.Api;

internal sealed class GalleryDateWorker(SqliteGalleryCatalog catalog, IConfiguration configuration) : BackgroundService
{
    // Inventories can continue while older items are being backfilled.
    private readonly Channel<bool> passes = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
        { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    public void Request() => passes.Writer.TryWrite(true);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var _ in passes.Reader.ReadAllAsync(stoppingToken))
            catalog.IndexMediaDates(stoppingToken, configuration["Gallery:FFprobe"] ?? "ffprobe");
    }
}
