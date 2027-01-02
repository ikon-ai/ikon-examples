using Planet.Feeds;
using Planet.Fusion;
using Planet.Gibs;

namespace Planet.Test;

// A story with no event at its centre must never lead: the section fronts that make one are refused,
// and so is a briefing that says it found nothing.
public class ArticleUrlTest
{
    [Theory]
    [InlineData("https://www.reuters.com/world/japan-lifts-tsunami-advisory-after-quake-2026-09-07/")]
    [InlineData("https://www.aljazeera.com/news/2026/9/7/storm-surge-floods-southern-port-city")]
    [InlineData("https://www.bbc.com/news/articles/c9wpzd5k1x3o")]
    [InlineData("https://apnews.com/article/iceland-volcano-eruption-lava-road-8f2a91c0")]
    public void AReportIsFiledUnderASlugNamingIt(string url)
    {
        Assert.True(ArticleUrl.IsArticle(url));
    }

    [Theory]
    [InlineData("https://www.bbc.com/news")]
    [InlineData("https://www.bbc.com/news/world/europe")]
    [InlineData("https://www.reuters.com/world/middle-east/")]
    [InlineData("https://www.aljazeera.com/where/iceland/")]
    [InlineData("https://en.wikipedia.org/wiki/2010_eruptions_of_Eyjafjallajökull")]
    [InlineData("https://www.reuters.com/")]
    public void ASectionFrontIsNotAReport(string url)
    {
        Assert.False(ArticleUrl.IsArticle(url));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("ftp://example.com/a-b-c-d-e")]
    public void NonsenseIsNotAReport(string? url)
    {
        Assert.False(ArticleUrl.IsArticle(url));
    }
}

public class WorthShowingTest
{
    [Fact]
    public void AModelSayingThereIsNoEventHereIsBelieved()
    {
        var cluster = ReportedCluster(48.5, 31.5);
        var draft = new BriefingDraft
        {
            Headline = "No verified incident data for this region",
            Where = "Ukraine",
            DescribesARealEvent = false,
        };

        Assert.False(BriefingSynthesizer.IsWorthShowing(cluster, draft, Compose(cluster, draft)));
    }

    // A paragraph about one country with the camera over another.
    [Fact]
    public void ABriefingThatDisagreesWithItsOwnPlaceIsDropped()
    {
        var cluster = ReportedCluster(48.5, 31.5);
        var draft = new BriefingDraft { Headline = "Flooding reported", Where = "Brazil" };

        Assert.False(BriefingSynthesizer.IsWorthShowing(cluster, draft, Compose(cluster, draft)));
    }

    [Fact]
    public void ABriefingThatAgreesWithItsOwnPlaceIsKept()
    {
        var cluster = ReportedCluster(50.4, 30.5);
        var draft = new BriefingDraft { Headline = "Power restored after the storm", Where = "Ukraine" };

        Assert.True(BriefingSynthesizer.IsWorthShowing(cluster, draft, Compose(cluster, draft)));
    }

    // An instrument places itself, so a cluster carrying one is where it says regardless of how the
    // prose names the region — and a wildfire the model calls "California" must not be dropped for
    // sitting a gazetteer span away from the entry of that name.
    [Fact]
    public void AnObservedClusterIsNeverDroppedForItsWording()
    {
        var cluster = ReportedCluster(48.5, 31.5) with
        {
            Signals =
            [
                new Signal
                {
                    Id = "eonet:1",
                    Source = SignalSource.Eonet,
                    Kind = SignalKind.Wildfire,
                    Title = "Fire",
                    Latitude = 48.5,
                    Longitude = 31.5,
                    HasPosition = true,
                    ObservedUtc = DateTimeOffset.UtcNow,
                },
            ],
        };

        var draft = new BriefingDraft { Headline = "Fire", Where = "Brazil" };

        Assert.True(BriefingSynthesizer.IsWorthShowing(cluster, draft, Compose(cluster, draft)));
    }

    // A place nobody has heard of cannot contradict anything, so it is not evidence of a merge.
    [Fact]
    public void AnUnknownPlaceNameIsNotTakenAsADisagreement()
    {
        var cluster = ReportedCluster(48.5, 31.5);
        var draft = new BriefingDraft { Headline = "Something", Where = "the northern approaches" };

        Assert.True(BriefingSynthesizer.IsWorthShowing(cluster, draft, Compose(cluster, draft)));
    }

    private static Briefing Compose(SignalCluster cluster, BriefingDraft draft)
    {
        return BriefingSynthesizer.Compose(cluster, [], draft, DateTimeOffset.UtcNow);
    }

    private static SignalCluster ReportedCluster(double latitude, double longitude)
    {
        return new SignalCluster
        {
            Signals =
            [
                new Signal
                {
                    Id = "web:1",
                    Source = SignalSource.WebSearch,
                    Kind = SignalKind.News,
                    Title = "A report",
                    Latitude = 0,
                    Longitude = 0,
                    HasPosition = false,
                    ObservedUtc = DateTimeOffset.UtcNow,
                },
            ],
            Latitude = latitude,
            Longitude = longitude,
            Kind = SignalKind.News,
            NewestUtc = DateTimeOffset.UtcNow,
            SpanKilometres = 600,
        };
    }
}

// Coverage is matched by keyword against a service that matches loosely. Observed on the wall: a
// hurricane briefing carrying four reports about a wildfire in British Columbia, saying so in its
// own agreement line while the panel under it read "1 satellite, 4 reported".
public class RelevantReportsTest
{
    [Fact]
    public void OnlyTheReportsTheModelVouchesForAreCounted()
    {
        var headlines = new[] { Report("apnews.com"), Report("ckom.com"), Report("hppr.org") };
        var draft = new BriefingDraft { RelevantReports = [0, 2] };

        var briefing = BriefingSynthesizer.Compose(Cluster(), headlines, draft, DateTimeOffset.UtcNow);

        Assert.Equal(2, briefing.NewsSignalCount);
        Assert.Equal(["apnews.com", "hppr.org"], briefing.Publishers);
    }

    // Vouching for none of them is an answer, and the wall says it has an observation and no
    // coverage rather than four sources it does not have.
    [Fact]
    public void NoneVouchedForMeansNoCoverage()
    {
        var headlines = new[] { Report("ckom.com"), Report("audacy.com") };
        var answered = new BriefingDraft { Headline = "Hurricane Marie off Baja California" };

        var briefing = BriefingSynthesizer.Compose(Cluster(), headlines, answered, DateTimeOffset.UtcNow);

        Assert.Equal(0, briefing.NewsSignalCount);
        Assert.Empty(briefing.Publishers);
        Assert.Equal("1 satellite signal", briefing.SourceLine);
    }

    // A synthesis that never ran said nothing about anyone's sourcing. Reading its silence as "none
    // of these count" would make every briefing look uncorroborated whenever the model is down,
    // which is a quiet, total loss of the half of this app that fuses reporting.
    [Fact]
    public void AFailedDraftLeavesTheReportsAsTheyWere()
    {
        var headlines = new[] { Report("ckom.com"), Report("audacy.com") };

        var briefing = BriefingSynthesizer.Compose(Cluster(), headlines, new BriefingDraft(), DateTimeOffset.UtcNow);

        Assert.Equal(2, briefing.NewsSignalCount);
    }

    [Fact]
    public void AnIndexOffTheEndIsIgnoredRatherThanThrowing()
    {
        var headlines = new[] { Report("apnews.com") };
        var draft = new BriefingDraft { RelevantReports = [0, 7, -1, 0] };

        var briefing = BriefingSynthesizer.Compose(Cluster(), headlines, draft, DateTimeOffset.UtcNow);

        Assert.Equal(1, briefing.NewsSignalCount);
    }

    private static Signal Report(string publisher)
    {
        return new Signal
        {
            Id = $"web:{publisher}",
            Source = SignalSource.WebSearch,
            Kind = SignalKind.News,
            Title = "A report",
            Latitude = 0,
            Longitude = 0,
            HasPosition = false,
            ObservedUtc = DateTimeOffset.UtcNow,
            Publisher = publisher,
        };
    }

    private static SignalCluster Cluster()
    {
        return new SignalCluster
        {
            Signals =
            [
                new Signal
                {
                    Id = "eonet:1",
                    Source = SignalSource.Eonet,
                    Kind = SignalKind.SevereStorm,
                    Title = "Hurricane Marie",
                    Latitude = 24.2,
                    Longitude = -123.4,
                    HasPosition = true,
                    ObservedUtc = DateTimeOffset.UtcNow,
                },
            ],
            Latitude = 24.2,
            Longitude = -123.4,
            Kind = SignalKind.SevereStorm,
            NewestUtc = DateTimeOffset.UtcNow,
            SpanKilometres = 600,
        };
    }
}

public class GibsImageryTileTest
{
    // The indices the probe measured against live GIBS: eight tiles across the world at zoom 3, the
    // first three of them empty for the current day.
    [Fact]
    public void TheWorldIsEightTilesAcrossAtZoomThree()
    {
        Assert.Equal(0, GibsImagery.TileOf(0, -179, 3).X);
        Assert.Equal(7, GibsImagery.TileOf(0, 179, 3).X);
        Assert.Equal(4, GibsImagery.TileOf(0, 1, 3).X);
    }

    // Row 3 is the band from the equator to about 41°N — the one the live probe measured as empty
    // for today and populated for every day before it.
    [Fact]
    public void RowsRunNorthToSouth()
    {
        Assert.Equal(4, GibsImagery.TileOf(0, 0, 3).Y);
        Assert.Equal(3, GibsImagery.TileOf(20, 0, 3).Y);
        Assert.Equal(2, GibsImagery.TileOf(50, 0, 3).Y);
        Assert.Equal(5, GibsImagery.TileOf(-50, 0, 3).Y);
    }

    // Past the Mercator limit the maths runs to infinity, and an index off the grid is a 400 from
    // GIBS on every probe.
    [Theory]
    [InlineData(90.0)]
    [InlineData(-90.0)]
    [InlineData(89.9)]
    public void ThePolesStayOnTheGrid(double latitude)
    {
        var (x, y) = GibsImagery.TileOf(latitude, 0, 3);

        Assert.InRange(x, 0, 7);
        Assert.InRange(y, 0, 7);
    }
}
