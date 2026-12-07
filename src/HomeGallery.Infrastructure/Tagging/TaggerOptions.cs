namespace HomeGallery.Infrastructure.Tagging;

public sealed class TaggerOptions
{
    public bool Enabled { get; init; }
    public Uri Comfy { get; init; } = new("http://127.0.0.1:8188");
    public Uri Ollama { get; init; } = new("http://127.0.0.1:11434");
    public string Encoder { get; init; } = "";
    public string InstructionsDirectory { get; init; } = "";
    public string BridgeState { get; init; } = "";

    public void Validate()
    {
        if (!Enabled) return;
        if (!Comfy.IsLoopback || !Ollama.IsLoopback || Comfy.Scheme != "http" || Ollama.Scheme != "http")
            throw new InvalidDataException("Use loopback HTTP addresses for the local model services.");
        if (string.IsNullOrWhiteSpace(Encoder) || !Directory.Exists(InstructionsDirectory) || !Directory.Exists(BridgeState))
            throw new InvalidDataException("Configure the vision encoder, instruction folder and shared Bridge state before enabling tagging.");
    }
}
