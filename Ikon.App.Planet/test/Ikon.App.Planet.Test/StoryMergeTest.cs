using Planet.Feeds;
using Planet.Fusion;

namespace Planet.Test;

// A news story is folded into a satellite event it lands on only when both are the same kind of thing.
// Matched on distance alone, anything near a wildfire became that wildfire's coverage.
public class StoryMergeTest
{
    private static SignalCluster At(SignalKind kind, double latitude, double span = 100) => new()
    {
        Signals = [],
        Latitude = latitude,
        Longitude = 0,
        Kind = kind,
        NewestUtc = DateTimeOffset.UnixEpoch,
        SpanKilometres = span,
    };

    // One degree of latitude is 111 km. A story covers what is within 400 km of it, or within its own span.
    [Theory]
    [InlineData(SignalKind.Flood, SignalKind.SevereStorm, 3, 100, true)]
    [InlineData(SignalKind.Flood, SignalKind.Flood, 5, 100, false)]
    [InlineData(SignalKind.Flood, SignalKind.Flood, 5, 600, true)]
    [InlineData(SignalKind.Wildfire, SignalKind.ManMade, 0, 100, false)]
    public void AStoryCoversANearbyEventOfItsOwnCategory(SignalKind seen, SignalKind story, double apart, double storySpan, bool covers)
    {
        Assert.Equal(covers, At(seen, 0).IsCoveredBy(At(story, apart, storySpan)));
    }
}
