using HomeGallery.Domain;

namespace HomeGallery.Application.Media;

public interface IMediaService
{
    Task<MediaResponse> OpenAsync(string id, string mode, bool prefetch, CancellationToken cancellationToken, bool publicOnly = false);
    Task<string> GetThumbnailAsync(MediaItem item, CancellationToken cancellationToken);
    Task<IReadOnlyList<byte[]>> GetTagFramesAsync(MediaItem item, CancellationToken cancellationToken);
    Task<MediaStatus> GetStatusAsync(CancellationToken cancellationToken);
    VideoPreparation StartVideoPreparation(string scope);
    void StopVideoPreparation();
}

public sealed record MediaResponse(string Path, string OriginalName);
public sealed record PreviewCount(int Ready, int Total, int Failed)
{
    public int Remaining => Total - Ready;
}

public sealed record PreviewStatus(bool Active, string Phase, int Done, int Failed,
    PreviewCount Thumbnails, PreviewCount Photos);

public sealed record VideoPreparation(bool Active = false, string Scope = "nsfw", int Done = 0, int Total = 0,
    int Converted = 0, int Direct = 0, int Failed = 0, string Phase = "Not started", int Percent = 0,
    string? Current = null, string? LastError = null);

public sealed record MediaStatus(PreviewStatus Previews, VideoPreparation Videos);
