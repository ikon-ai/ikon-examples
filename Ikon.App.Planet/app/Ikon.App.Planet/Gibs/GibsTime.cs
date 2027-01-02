namespace Planet.Gibs;

// A layer plus the instant it is being shown at, resolved to the exact string GIBS wants in the
// tile path and to a sentence a person can hear. `IsLatest` means the path asks the service for
// whatever it has newest rather than naming a time, in which case `Instant` is only an estimate for
// display and must not be presented as the frame's actual timestamp.
// A layer without times has no age, and an empty `SpokenAge`.
public readonly record struct GibsFrame(GibsLayer Layer, DateTimeOffset Instant, string TimeSegment, string SpokenAge, bool IsLatest = false)
{
    // What is on screen, for a caption or a sentence: "True colour, from yesterday".
    public string Label => SpokenAge.Length == 0 ? Layer.Title : $"{Layer.Title}, {SpokenAge}";
}

public static class GibsTime
{
    // Every separator is quoted and the culture is pinned. Unescaped, ':' and '-' are placeholders
    // for whatever the current culture uses, so on a machine that writes times as 18.20 the tile
    // path silently becomes one GIBS has never heard of and every tile comes back 404.
    private const string DateFormat = "yyyy'-'MM'-'dd";
    private const string TimestampFormat = "yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'";

    // GIBS resolves the literal "default" to the newest frame it has. A time computed from a fixed lag
    // would often name a frame that does not exist, which is a 404 on every tile. The lag only says
    // roughly how old the picture is.
    public static GibsFrame Latest(GibsLayer layer, DateTimeOffset utcNow)
    {
        if (layer.Cadence == GibsCadence.Static)
        {
            return new GibsFrame(layer, utcNow, "", "");
        }

        var estimate = utcNow - layer.Lag;

        var spoken = layer.Cadence == GibsCadence.Daily
            ? SpokenAge(new DateTimeOffset(estimate.Year, estimate.Month, estimate.Day, 0, 0, 0, TimeSpan.Zero), utcNow, daily: true)
            : "from the latest frame";

        return new GibsFrame(layer, estimate, "default", spoken, IsLatest: true);
    }

    // The newest day the satellites have finished. A day is filled in orbit by orbit, and the last orbits
    // take some hours to be processed, so until then part of the planet is missing from it.
    public static DateTimeOffset NewestWholeDay(DateTimeOffset utcNow)
    {
        return new DateTimeOffset((utcNow.ToUniversalTime() - TimeSpan.FromHours(32)).Date, TimeSpan.Zero);
    }

    // Snap an arbitrary instant onto the layer's publishing grid. Daily layers take the UTC date,
    // sub-daily ones round down to the period — asking for a timestamp between frames returns 404,
    // which on a map is indistinguishable from "nothing happened there".
    public static GibsFrame At(GibsLayer layer, DateTimeOffset instant, DateTimeOffset utcNow)
    {
        var utc = instant.ToUniversalTime();

        switch (layer.Cadence)
        {
            case GibsCadence.Static:
                return new GibsFrame(layer, utc, "", "");

            case GibsCadence.Daily:
            {
                var day = new DateTimeOffset(utc.Year, utc.Month, utc.Day, 0, 0, 0, TimeSpan.Zero);
                return new GibsFrame(layer, day, day.ToString(DateFormat, CultureInfo.InvariantCulture), SpokenAge(day, utcNow, daily: true));
            }

            case GibsCadence.TenMinute:
            case GibsCadence.ThirtyMinute:
            {
                var step = layer.Cadence == GibsCadence.TenMinute ? 10 : 30;
                var minute = utc.Minute - (utc.Minute % step);
                var slot = new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, minute, 0, TimeSpan.Zero);
                return new GibsFrame(layer, slot, slot.ToString(TimestampFormat, CultureInfo.InvariantCulture), SpokenAge(slot, utcNow, daily: false));
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(layer), layer.Cadence, "unknown cadence");
        }
    }

    // The address of the layer's tiles, with the map's own placeholders in it. The row comes before the
    // column, and a layer without times has no time segment.
    public static string TileUrlTemplate(GibsFrame frame)
    {
        var layer = frame.Layer;
        var time = string.IsNullOrEmpty(frame.TimeSegment) ? "" : $"{frame.TimeSegment}/";

        return $"{GibsCatalog.Endpoint}/{layer.Id}/default/{time}{layer.TileMatrixSet}/{{z}}/{{y}}/{{x}}.{layer.Extension}";
    }

    private static string SpokenAge(DateTimeOffset frame, DateTimeOffset utcNow, bool daily)
    {
        var age = utcNow - frame;

        if (daily)
        {
            var days = (int)Math.Floor(age.TotalDays);

            return days switch
            {
                <= 0 => "from today",
                1 => "from yesterday",
                < 7 => $"from {days} days ago",
                < 60 => $"from {days / 7} weeks ago",
                _ => $"from {frame.ToString("MMMM yyyy", CultureInfo.InvariantCulture)}",
            };
        }

        var minutes = (int)Math.Round(age.TotalMinutes);

        return minutes switch
        {
            < 2 => "from a moment ago",
            < 90 => $"from {minutes} minutes ago",
            _ => $"from {(int)Math.Round(age.TotalHours)} hours ago",
        };
    }
}
