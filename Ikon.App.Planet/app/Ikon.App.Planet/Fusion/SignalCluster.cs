using Planet.Feeds;
using Planet.Voice;

namespace Planet.Fusion;

// Signals that describe one thing happening in one place. What makes them one story is only
// distance, time and kind — no source is trusted to say "this is the same event as that", because
// no two of these feeds share an identifier for anything.
public sealed record SignalCluster
{
    public required IReadOnlyList<Signal> Signals { get; init; }

    public required double Latitude { get; init; }

    public required double Longitude { get; init; }

    public required SignalKind Kind { get; init; }

    public required DateTimeOffset NewestUtc { get; init; }

    // Roughly how wide the thing is, from how far its own signals spread. A single detection has no
    // extent of its own, so it gets the smallest framing the wall uses rather than a zoom that would
    // put one pixel of fire across the whole screen.
    public required double SpanKilometres { get; init; }

    public string Title => Signals
        .OrderByDescending(s => s.Source == SignalSource.Eonet)
        .ThenByDescending(s => s.MagnitudeValue ?? 0)
        .First()
        .Title;

    public double TotalMagnitude => Signals.Sum(s => s.MagnitudeValue ?? 0);

    public int SourceCount => Signals.Select(s => s.Source).Distinct().Count();

    // A news story near something the satellites saw, and of the same category, is coverage of it
    // rather than a second event.
    public bool IsCoveredBy(SignalCluster story) =>
        WatchFocusRules.CategoryOf(Kind) == WatchFocusRules.CategoryOf(story.Kind)
        && Camera.DistanceKilometres(Latitude, Longitude, story.Latitude, story.Longitude) < Math.Max(400, story.SpanKilometres);
}

public static class SignalClusterer
{
    // Two fires 200 km apart are two fires; two reports of the same storm 200 km apart are one
    // storm. The radius is per-kind because the underlying phenomena are not the same size.
    public static double RadiusFor(SignalKind kind)
    {
        return kind switch
        {
            SignalKind.SevereStorm => 600,
            SignalKind.SeaIce => 500,
            SignalKind.Drought => 500,
            SignalKind.DustHaze => 400,
            SignalKind.Flood => 250,
            SignalKind.Wildfire => 150,
            SignalKind.Volcano => 60,
            SignalKind.Earthquake => 150,
            _ => 250,
        };
    }

    // How wide to frame a cluster whose own signals give it no extent — a hurricane reported as one
    // EONET point is still a hurricane. Framing every such event at the same tight span puts the
    // camera inside a storm and fills the wall with one blurred cloud.
    public static double MinimumSpanFor(SignalKind kind)
    {
        return kind switch
        {
            SignalKind.SevereStorm => 900,
            SignalKind.SeaIce => 700,
            SignalKind.Drought => 700,
            SignalKind.DustHaze => 600,
            SignalKind.Flood => 350,
            SignalKind.Earthquake => 300,
            SignalKind.TemperatureExtreme => 500,
            SignalKind.Wildfire => 120,
            SignalKind.Volcano => 90,
            SignalKind.Landslide => 90,
            _ => 250,
        };
    }

    // Single-link agglomeration over a small set. The feeds together carry hundreds of placed
    // signals per refresh, not hundreds of thousands, so the quadratic pass costs nothing and avoids
    // the arbitrary grid boundaries that split a fire complex in half.
    public static IReadOnlyList<SignalCluster> Cluster(IReadOnlyList<Signal> signals)
    {
        var placed = signals.Where(s => s.HasPosition).ToArray();
        var assigned = new int[placed.Length];
        Array.Fill(assigned, -1);
        var groups = new List<List<Signal>>();

        for (var i = 0; i < placed.Length; i++)
        {
            if (assigned[i] >= 0)
            {
                continue;
            }

            var group = new List<Signal>();
            var queue = new Queue<int>();
            queue.Enqueue(i);
            assigned[i] = groups.Count;

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                group.Add(placed[current]);

                for (var j = 0; j < placed.Length; j++)
                {
                    if (assigned[j] >= 0 || placed[j].Kind != placed[current].Kind)
                    {
                        continue;
                    }

                    var radius = RadiusFor(placed[current].Kind);

                    if (Camera.DistanceKilometres(placed[current].Latitude, placed[current].Longitude,
                            placed[j].Latitude, placed[j].Longitude) > radius)
                    {
                        continue;
                    }

                    assigned[j] = groups.Count;
                    queue.Enqueue(j);
                }
            }

            groups.Add(group);
        }

        return groups.Select(Build).ToArray();
    }

    private static SignalCluster Build(List<Signal> group)
    {
        var latitude = group.Average(s => s.Latitude);
        var longitude = group.Average(s => s.Longitude);

        var spread = group.Count == 1
            ? 0
            : group.Max(s => Camera.DistanceKilometres(latitude, longitude, s.Latitude, s.Longitude));

        return new SignalCluster
        {
            Signals = group,
            Latitude = latitude,
            Longitude = longitude,
            Kind = group[0].Kind,
            NewestUtc = group.Max(s => s.ObservedUtc),
            SpanKilometres = Math.Max(MinimumSpanFor(group[0].Kind), spread * 2.6),
        };
    }
}
