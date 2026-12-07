namespace HomeGallery.Infrastructure.Tagging;

internal sealed class BridgeLease : IDisposable
{
    private readonly FileStream file;
    private readonly string tokenPath;
    public string Token { get; } = Guid.NewGuid().ToString("N");

    private BridgeLease(FileStream file, string tokenPath)
    {
        this.file = file;
        this.tokenPath = tokenPath;
        File.WriteAllText(tokenPath, Token);
    }

    public static BridgeLease? TryAcquire(string directory)
    {
        var stream = new FileStream(Path.Combine(directory, "gpu-resource.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.ReadWrite);
        try
        {
            if (OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("Shared Bridge leases require Windows or Linux.");
            try { stream.Lock(0, 1); }
            catch (IOException) { stream.Dispose(); return null; }
            return new BridgeLease(stream, Path.Combine(directory, "gpu-resource-token.txt"));
        }
        catch { stream.Dispose(); throw; }
    }

    public void Dispose()
    {
        try { File.WriteAllText(tokenPath, ""); }
        finally { file.Dispose(); }
    }
}
