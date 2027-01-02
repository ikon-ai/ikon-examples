using Planet.Feeds;

namespace Ikon.App.Planet.Test;

// Parsers run against payloads captured from the live services, so a change in their shape is
// caught here rather than by a wall that quietly stops finding events.
public class FeedParsingTest
{
    private static string Resource(string name)
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "resources", name));
    }

    [Fact]
    public void EonetEventsBecomeSignals()
    {
        var signals = EonetClient.Parse(Resource("eonet-events.json"));

        Assert.NotEmpty(signals);
        Assert.All(signals, s => Assert.Equal(SignalSource.Eonet, s.Source));
        Assert.All(signals, s => Assert.StartsWith("eonet:", s.Id, StringComparison.Ordinal));
        Assert.All(signals, s => Assert.InRange(s.Latitude, -90, 90));
        Assert.All(signals, s => Assert.InRange(s.Longitude, -180, 180));
        Assert.All(signals, s => Assert.True(s.HasPosition));
    }

    [Fact]
    public void EonetCategoriesMapToKinds()
    {
        var kinds = EonetClient.Parse(Resource("eonet-events.json")).Select(s => s.Kind).ToArray();

        Assert.Contains(SignalKind.Wildfire, kinds);
        Assert.Contains(SignalKind.SeaIce, kinds);
        Assert.DoesNotContain(SignalKind.Unknown, kinds);
    }

    // An EONET event is a track, not a point. Taking the wrong end of it parks a storm where it was
    // a week ago, which looks exactly like a working app until someone checks.
    [Fact]
    public void EonetTakesTheNewestPointOfATrack()
    {
        const string json = """
            {"events":[{"id":"X","title":"Drifting thing","categories":[{"id":"seaLakeIce"}],
             "geometry":[
               {"date":"2026-01-01T00:00:00Z","type":"Point","coordinates":[10.0,20.0]},
               {"date":"2026-03-01T00:00:00Z","type":"Point","coordinates":[11.0,21.0]},
               {"date":"2026-02-01T00:00:00Z","type":"Point","coordinates":[12.0,22.0]}]}]}
            """;

        var signal = Assert.Single(EonetClient.Parse(json));

        Assert.Equal(21.0, signal.Latitude);
        Assert.Equal(11.0, signal.Longitude);
    }

    [Fact]
    public void EonetPolygonsCollapseToTheirCentre()
    {
        const string json = """
            {"events":[{"id":"P","title":"Area","categories":[{"id":"floods"}],
             "geometry":[{"date":"2026-05-01T00:00:00Z","type":"Polygon",
               "coordinates":[[[0.0,0.0],[10.0,0.0],[10.0,10.0],[0.0,10.0]]]}]}]}
            """;

        var signal = Assert.Single(EonetClient.Parse(json));

        Assert.Equal(5.0, signal.Latitude, 3);
        Assert.Equal(5.0, signal.Longitude, 3);
    }

    [Fact]
    public void EonetSurvivesAnEventWithNoUsableGeometry()
    {
        const string json = """
            {"events":[{"id":"A","title":"No place","categories":[{"id":"wildfires"}],"geometry":[]},
                       {"id":"B","title":"Placed","categories":[{"id":"wildfires"}],
                        "geometry":[{"date":"2026-05-01T00:00:00Z","type":"Point","coordinates":[1.0,2.0]}]}]}
            """;

        var signal = Assert.Single(EonetClient.Parse(json));

        Assert.Equal("eonet:B", signal.Id);
    }

    [Fact]
    public void EonetReturnsNothingForAnUnexpectedShape()
    {
        Assert.Empty(EonetClient.Parse("""{"error":"nope"}"""));
        Assert.Empty(EonetClient.Parse("""{"events":{}}"""));
    }

    // Dozens of planned burns are open at any time, and one led the list on the first run.
    [Fact]
    public void EonetLeavesOutPlannedBurns()
    {
        const string json = """
            {"events":[{"id":"B","title":"Prescribed Fire Rx Newton 0510, Newton, Texas","categories":[{"id":"wildfires"}],
              "geometry":[{"date":"2026-05-01T00:00:00Z","type":"Point","coordinates":[1.0,2.0]}]}]}
            """;

        Assert.Empty(EonetClient.Parse(json));
    }
}
