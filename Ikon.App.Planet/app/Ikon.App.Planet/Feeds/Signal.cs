namespace Planet.Feeds;

public enum SignalSource
{
    Eonet,
    WebSearch,
}

public enum SignalKind
{
    Unknown,
    Wildfire,
    SevereStorm,
    Volcano,
    Flood,
    Earthquake,
    SeaIce,
    Drought,
    DustHaze,
    Landslide,
    Snow,
    TemperatureExtreme,
    WaterColour,
    ManMade,
    News,
}

public enum WatchFocus
{
    Everything,
    Nature,
    News,
}

public static class WatchFocusRules
{
    public static WatchFocus CategoryOf(SignalKind kind)
    {
        return kind switch
        {
            SignalKind.News or SignalKind.ManMade => WatchFocus.News,
            _ => WatchFocus.Nature,
        };
    }

    public static bool Matches(WatchFocus focus, SignalKind kind)
    {
        return focus == WatchFocus.Everything || CategoryOf(kind) == focus;
    }

    public static string Label(WatchFocus focus)
    {
        return focus switch
        {
            WatchFocus.Nature => "Nature",
            WatchFocus.News => "News",
            _ => "Everything",
        };
    }

    public static WatchFocus Parse(string? value)
    {
        var said = (value ?? "").Trim().ToLowerInvariant();

        if (said.Contains("weather") || said.Contains("nature") || said.Contains("natural") ||
            said.Contains("disaster") || said.Contains("storm"))
        {
            return WatchFocus.Nature;
        }

        if (said.Contains("news"))
        {
            return WatchFocus.News;
        }

        return WatchFocus.Everything;
    }
}

// One observation from one source, in the only shape the rest of the app knows about. Whatever the
// feed called it, by the time it is a Signal it has a position, a time and a kind — the clusterer
// and the synthesiser never learn which service it came from.
public sealed record Signal
{
    public required string Id { get; init; }

    public required SignalSource Source { get; init; }

    public required SignalKind Kind { get; init; }

    public required string Title { get; init; }

    public required double Latitude { get; init; }

    public required double Longitude { get; init; }

    public required DateTimeOffset ObservedUtc { get; init; }

    // Null for a signal that carries no position of its own — a news article geolocated no further
    // than its source country. The clusterer keeps these apart from placed signals until the
    // synthesiser has proposed an area for them.
    public bool HasPosition { get; init; } = true;

    public string? Url { get; init; }

    public string? Publisher { get; init; }

    public string? Country { get; init; }

    public double? MagnitudeValue { get; init; }

    public string? MagnitudeUnit { get; init; }

    public string? Detail { get; init; }

    // Something somebody wrote, rather than something an instrument measured. The distinction is
    // what the confidence ceiling and the source counts are built on, so it lives here rather than
    // being re-derived from the source at each call site.
    public bool IsCoverage => Source == SignalSource.WebSearch;

    public string Where => Country ?? $"{Math.Abs(Latitude):F1}°{(Latitude >= 0 ? "N" : "S")} {Math.Abs(Longitude):F1}°{(Longitude >= 0 ? "E" : "W")}";
}
