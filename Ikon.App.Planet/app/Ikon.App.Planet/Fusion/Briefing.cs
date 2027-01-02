using Planet.Feeds;

namespace Planet.Fusion;

// A place named in the reporting: a damaged bridge, a closed port, a town being evacuated.
public sealed record BriefingIncident(string Label, double Latitude, double Longitude);

// One story: what several independent reports and the satellites add up to, never a single report.
public sealed record Briefing
{
    public required string Id { get; init; }

    public required string Headline { get; init; }

    public required string Synthesis { get; init; }

    public required string Where { get; init; }

    public required double Latitude { get; init; }

    public required double Longitude { get; init; }

    public required double SpanKilometres { get; init; }

    public required SignalKind Kind { get; init; }

    // 0 to 1. Low means the reports disagree or there is only one of them, and the wall says so out
    // loud rather than quietly rendering a guess at full confidence.
    public required double Confidence { get; init; }

    // One line naming what the sources agree on and what they do not. Empty when there is only one
    // source, which is itself the honest answer.
    public required string Agreement { get; init; }

    public required string SuggestedLayerId { get; init; }

    public required IReadOnlyList<string> Publishers { get; init; }

    public IReadOnlyList<BriefingIncident> Incidents { get; init; } = [];

    public required int SatelliteSignalCount { get; init; }

    public required int NewsSignalCount { get; init; }

    public required DateTimeOffset UpdatedUtc { get; init; }

    public required double Priority { get; init; }

    public string SourceLine => (SatelliteSignalCount, NewsSignalCount) switch
    {
        (0, 0) => "no sources",
        (_, 0) => $"{SatelliteSignalCount} satellite {(SatelliteSignalCount == 1 ? "signal" : "signals")}",
        (0, _) => $"{NewsSignalCount} {(NewsSignalCount == 1 ? "report" : "reports")}",
        _ => $"{SatelliteSignalCount} satellite, {NewsSignalCount} reported",
    };
}

public static class BriefingPriority
{
    // Only what belongs to the chosen category, what mentions the named subject first. An empty
    // result is a real answer and stays empty.
    public static IReadOnlyList<Briefing> ForFocus(IEnumerable<Briefing> briefings, WatchFocus focus, string? topic)
    {
        return briefings
            .Where(b => focus == WatchFocus.Everything
                        || WatchFocusRules.Matches(focus, b.Kind)
                        || (!string.IsNullOrWhiteSpace(topic) && MentionsTopic(b, topic)))
            .OrderBy(b => !string.IsNullOrWhiteSpace(topic) && MentionsTopic(b, topic) ? 0 : 1)
            .ThenByDescending(b => b.Priority)
            .ToArray();
    }

    private static bool MentionsTopic(Briefing briefing, string topic)
    {
        var needle = topic.Trim();

        return briefing.Headline.Contains(needle, StringComparison.OrdinalIgnoreCase)
               || briefing.Where.Contains(needle, StringComparison.OrdinalIgnoreCase)
               || briefing.Synthesis.Contains(needle, StringComparison.OrdinalIgnoreCase)
               || briefing.Incidents.Any(i => i.Label.Contains(needle, StringComparison.OrdinalIgnoreCase));
    }


    // Arithmetic rather than a second model call, so the order is the same from one refresh to the next.
    public static double Score(SignalCluster cluster, int newsCount, DateTimeOffset utcNow)
    {
        var hours = Math.Max(0, (utcNow - cluster.NewestUtc).TotalHours);
        var freshness = Math.Exp(-hours / 36.0);

        // Corroboration counts for more than volume: a second independent source says more than a
        // hundred more detections from the one that already reported.
        var corroboration = Math.Log2(1 + cluster.SourceCount + Math.Min(newsCount, 12));

        var magnitude = Math.Log10(1 + cluster.TotalMagnitude) / 3.0;

        return (KindWeight(cluster.Kind) + magnitude) * (0.35 + 0.65 * freshness) * (0.6 + 0.4 * corroboration);
    }

    // How much a kind of event earns a place on a shared screen before anything else is known about
    // it. Eruptions and quakes are rare and consequential; sea ice is neither, and gets its place
    // from magnitude and corroboration instead.
    private static double KindWeight(SignalKind kind)
    {
        return kind switch
        {
            // Human events lead, because everything the satellites report is a natural hazard and
            // without this the whole list is weather.
            SignalKind.ManMade => 1.05,
            SignalKind.Volcano => 1.0,
            SignalKind.Earthquake => 1.0,
            SignalKind.SevereStorm => 0.95,
            SignalKind.Flood => 0.9,
            SignalKind.News => 0.85,
            SignalKind.Wildfire => 0.8,
            SignalKind.Landslide => 0.75,
            SignalKind.TemperatureExtreme => 0.6,
            SignalKind.DustHaze => 0.55,
            SignalKind.Drought => 0.5,
            SignalKind.SeaIce => 0.4,
            SignalKind.Snow => 0.35,
            SignalKind.WaterColour => 0.3,
            _ => 0.4,
        };
    }
}
