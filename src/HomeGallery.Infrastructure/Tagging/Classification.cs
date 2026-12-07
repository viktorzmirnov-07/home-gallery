using System.Text.Json;
using System.Text.RegularExpressions;

namespace HomeGallery.Infrastructure.Tagging;

public static partial class Classification
{
    [GeneratedRegex(@"^[\w() -]{1,80}$")]
    private static partial Regex ValidName();
    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
    [GeneratedRegex(@"^```(?:json)?\s*|\s*```$")]
    private static partial Regex CodeFence();

    public static IReadOnlySet<string> Parse(string output, IReadOnlySet<string>? allowed)
    {
        using var json = JsonDocument.Parse(CodeFence().Replace(output.Trim(), ""));
        if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("tags", out var tags)
            || tags.ValueKind != JsonValueKind.Array || tags.GetArrayLength() > 20)
            throw new InvalidDataException("Expected a JSON object with at most 20 tags.");
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tag in tags.EnumerateArray())
        {
            string? name;
            if (tag.ValueKind == JsonValueKind.String) name = tag.GetString();
            else if (tag.ValueKind == JsonValueKind.Object && tag.TryGetProperty("name", out var label) &&
                label.ValueKind == JsonValueKind.String && tag.TryGetProperty("confidence", out var confidence)
                && confidence.ValueKind == JsonValueKind.Number && confidence.TryGetDouble(out var score) && score is >= .85 and <= 1)
                name = label.GetString();
            else continue;
            name = Whitespace().Replace(name!.Trim().ToLowerInvariant(), "_");
            if (ValidName().IsMatch(name) && (allowed == null || allowed.Contains(name))) result.Add(name);
        }
        return result;
    }
}
