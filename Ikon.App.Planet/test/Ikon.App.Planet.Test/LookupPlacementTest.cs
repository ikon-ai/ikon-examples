using Planet.Fusion;

namespace Planet.Test;

// An answer about a place must also move the globe to that place.
public class LookupPlacementTest
{
    [Fact]
    public void ACityIsFramedAsACity()
    {
        var placed = Locate(new LookupDraft
        {
            Answered = true,
            Answer = "The museum opened in Tehran.",
            Place = "Tehran",
            Latitude = 35.7,
            Longitude = 51.4,
            SpanKilometres = 30,
        });

        Assert.Equal("Tehran", placed.Place);
        Assert.Equal(30, placed.SpanKilometres);

        // As close as the imagery goes, not a country-scale view.
        Assert.True(Planet.Voice.Camera.ZoomForSpan(placed.SpanKilometres!.Value, placed.Latitude!.Value) >= 9);
    }

    // The floor was 20 km — wider than a city — so a city-sized span was replaced by a region.
    [Fact]
    public void ASmallSpanIsKeptRatherThanWidened()
    {
        var placed = Locate(new LookupDraft
        {
            Answered = true,
            Answer = "The new terminal is at the airport.",
            Place = "Mehrabad",
            Latitude = 35.69,
            Longitude = 51.31,
            SpanKilometres = 8,
        });

        Assert.Equal(8, placed.SpanKilometres);
    }

    // A name with no coordinates still has to reach the map where the gazetteer knows it.
    [Fact]
    public void ANamedRegionFallsBackToTheGazetteer()
    {
        var placed = Locate(new LookupDraft
        {
            Answered = true,
            Answer = "The harvest has started there.",
            Place = "Ukraine",
        });

        Assert.Equal("Ukraine", placed.Place);
        Assert.NotNull(placed.Latitude);
        Assert.InRange(placed.Latitude!.Value, 44, 53);
    }

    // An answer about nowhere must not move the camera to nowhere.
    [Fact]
    public void AnAnswerAboutNothingGeographicMovesNothing()
    {
        var placed = Locate(new LookupDraft
        {
            Answered = true,
            Answer = "The two accounts differ on the number.",
            Place = "",
        });

        Assert.Null(placed.Place);
        Assert.Null(placed.Latitude);
    }

    // 0,0 is what a model returns when it has no idea, and it is in the Gulf of Guinea.
    [Fact]
    public void NullIslandIsNotAPlace()
    {
        var placed = Locate(new LookupDraft
        {
            Answered = true,
            Answer = "Somewhere.",
            Place = "a place nobody has heard of",
            Latitude = 0,
            Longitude = 0,
        });

        Assert.Null(placed.Latitude);
    }

    private static LookupResult Locate(LookupDraft draft)
    {
        return Lookup.Locate(draft, draft.Answer, []);
    }
}
