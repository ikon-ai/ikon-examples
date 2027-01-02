using Planet.Gibs;
using Planet.Voice;

namespace Ikon.App.Planet.Test;

public class CameraTest
{
    private static readonly GibsLayer Deep = GibsCatalog.ById("VIIRS_NOAA20_CorrectedReflectance_TrueColor")!;
    private static readonly GibsLayer Shallow = GibsCatalog.ById("IMERG_Precipitation_Rate_30min")!;

    private static Viewport At(double zoom) => new(50, 10, zoom, 45, 0, 55, 20);

    [Theory]
    [InlineData(VoiceMagnitude.Slight, 1.0)]
    [InlineData(VoiceMagnitude.Normal, 2.0)]
    [InlineData(VoiceMagnitude.Large, 4.0)]
    public void ZoomStepsGrowWithTheMagnitude(VoiceMagnitude magnitude, double expected)
    {
        Assert.Equal(expected, Camera.ZoomStep(magnitude));
    }

    [Fact]
    public void ARelativeZoomIsAppliedToWhatTheMapIsShowing()
    {
        var (zoom, clamped) = Camera.Zoom(At(5), Camera.ZoomStep(VoiceMagnitude.Slight), Deep);

        Assert.Equal(6, zoom);
        Assert.False(clamped);
    }

    // "Closer" past what the imagery serves has to be reported, not silently ignored: the wall says
    // this is as close as it goes, which is the difference between an answer and a dead control.
    [Fact]
    public void ZoomingPastTheLayerReportsThatItWasClamped()
    {
        var (zoom, clamped) = Camera.Zoom(At(8.5), 4, Deep);

        Assert.Equal(Deep.MaxZoom, zoom);
        Assert.True(clamped);
    }

    [Fact]
    public void ZoomingOutStopsAtTheWholeWorld()
    {
        var (zoom, clamped) = Camera.Zoom(At(3), -12, Deep);

        Assert.Equal(Camera.MinZoom, zoom);
        Assert.True(clamped);
    }

    // Switching to a shallower product while zoomed deep is the other way the wall goes black.
    [Fact]
    public void ClampFollowsTheLayerNotTheMap()
    {
        Assert.Equal(Shallow.MaxZoom, Camera.Clamp(9, Shallow));
        Assert.Equal(7, Camera.Clamp(7, Deep));
    }

    [Fact]
    public void ZoomForSpanShowsAWiderAreaAtALowerZoom()
    {
        var city = Camera.ZoomForSpan(60, 50);
        var sea = Camera.ZoomForSpan(1400, 50);
        var continent = Camera.ZoomForSpan(6000, 50);

        Assert.True(city > sea);
        Assert.True(sea > continent);
    }

    // Longitude degrees shrink toward the poles, so the same span needs a different zoom at
    // different latitudes — a 700 km shot over Svalbard is not a 700 km shot over Kenya.
    [Fact]
    public void ZoomForSpanAccountsForLatitude()
    {
        Assert.True(Camera.ZoomForSpan(700, 78) < Camera.ZoomForSpan(700, 0));
    }

    [Fact]
    public void ZoomForSpanStaysInsideTheUsableRange()
    {
        Assert.InRange(Camera.ZoomForSpan(0.5, 0), Camera.MinZoom, 9);
        Assert.InRange(Camera.ZoomForSpan(40000, 0), Camera.MinZoom, 9);
        Assert.InRange(Camera.ZoomForSpan(-5, 0), Camera.MinZoom, 9);

        // A country-sized span must still be framed as a country, whatever the ceiling allows.
        Assert.InRange(Camera.ZoomForSpan(900, 48), Camera.MinZoom, 8);
    }

    [Fact]
    public void PanningMovesByAFractionOfWhatIsOnScreen()
    {
        var (latitude, _) = Camera.Pan(At(5), PanDirection.North, VoiceMagnitude.Slight);

        // The viewport spans ten degrees of latitude, so a slight move is three of them.
        Assert.Equal(53, latitude, 3);
    }

    // From a view of the whole globe, a fraction of everything visible lands on the far side.
    [Fact]
    public void PanningFromTheWholeGlobeStaysOnThisSide()
    {
        var globe = new Viewport(0, 0, 3, -90, -180, 90, 180);
        var (_, longitude) = Camera.Pan(globe, PanDirection.East, VoiceMagnitude.Normal);

        Assert.InRange(longitude, 20, 90);
    }

    [Fact]
    public void PanningStopsShortOfThePoles()
    {
        var polar = new Viewport(80, 10, 3, 70, 0, 89, 20);
        var (latitude, _) = Camera.Pan(polar, PanDirection.North, VoiceMagnitude.Full);

        Assert.InRange(latitude, -82, 82);
    }

    [Fact]
    public void PanningEastPastTheAntimeridianWrapsAround()
    {
        var edge = new Viewport(0, 178, 4, -10, 168, 10, 188);
        var (_, longitude) = Camera.Pan(edge, PanDirection.East, VoiceMagnitude.Normal);

        Assert.InRange(longitude, -180, 180);
        Assert.True(longitude < 0);
    }

    [Theory]
    [InlineData(190, -170)]
    [InlineData(-190, 170)]
    [InlineData(180, -180)]
    [InlineData(45, 45)]
    public void LongitudeWrapsIntoTheStandardRange(double input, double expected)
    {
        Assert.Equal(expected, Camera.WrapLongitude(input), 6);
    }

    [Fact]
    public void DistanceMatchesAKnownGreatCircle()
    {
        // London to Paris, about 344 km.
        var km = Camera.DistanceKilometres(51.5, -0.13, 48.86, 2.35);

        Assert.InRange(km, 330, 355);
    }

    [Fact]
    public void DistanceIsZeroForTheSamePoint()
    {
        Assert.Equal(0, Camera.DistanceKilometres(10, 20, 10, 20), 6);
    }

    [Fact]
    public void ViewportContainsWhatIsInsideIt()
    {
        var viewport = At(5);

        Assert.True(viewport.Contains(50, 10));
        Assert.False(viewport.Contains(60, 10));
        Assert.False(viewport.Contains(50, 30));
    }

    // A viewport straddling the antimeridian reports a west edge greater than its east edge, and a
    // naive range check then says nothing is on screen.
    [Fact]
    public void ViewportContainsAcrossTheAntimeridian()
    {
        var straddling = new Viewport(0, 180, 4, -10, 170, 10, -170);

        Assert.True(straddling.Contains(0, 175));
        Assert.True(straddling.Contains(0, -175));
        Assert.False(straddling.Contains(0, 0));
    }
}
