using System.Globalization;
using System.Text.Json.Serialization;

namespace HomeGallery.Domain;

public sealed record MediaDate(string Value, string Source)
{
    // Keep the stored camera wall time intact for display. For comparisons only,
    // use the Gallery PC's local zone if the original didn't record an offset.
    [JsonIgnore]
    public long UtcTicks { get; } = DateTimeOffset.Parse(Value, CultureInfo.InvariantCulture,
        DateTimeStyles.AssumeLocal).UtcTicks;

    public static MediaDate FromModified(long nanoseconds) => new(
        DateTime.UnixEpoch.AddTicks(nanoseconds / 100L).ToString("O", CultureInfo.InvariantCulture), "modified");
}
