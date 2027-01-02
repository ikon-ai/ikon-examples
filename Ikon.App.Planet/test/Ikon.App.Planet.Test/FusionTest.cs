using Planet.Feeds;
using Planet.Fusion;
using Planet.Gibs;
using Planet.Voice;

namespace Ikon.App.Planet.Test;

public class FusionTest
{
    private static readonly DateTimeOffset Now = new(2026, 9, 6, 12, 0, 0, TimeSpan.Zero);

    private static Signal Fire(string id, double latitude, double longitude, double power = 10, int hoursAgo = 1)
    {
        return new Signal
        {
            Id = id,
            Source = SignalSource.Eonet,
            Kind = SignalKind.Wildfire,
            Title = "Active fire detection",
            Latitude = latitude,
            Longitude = longitude,
            ObservedUtc = Now.AddHours(-hoursAgo),
            MagnitudeValue = power,
            MagnitudeUnit = "MW",
        };
    }

    private static Signal News(string id, string publisher)
    {
        return new Signal
        {
            Id = id,
            Source = SignalSource.WebSearch,
            Kind = SignalKind.News,
            Title = $"Something happened, says {publisher}",
            Latitude = 0,
            Longitude = 0,
            HasPosition = false,
            ObservedUtc = Now.AddHours(-2),
            Publisher = publisher,
            Url = $"https://{publisher}/story",
        };
    }

    [Fact]
    public void NearbySignalsOfOneKindBecomeOneCluster()
    {
        var clusters = SignalClusterer.Cluster([Fire("a", 38.1, 23.4), Fire("b", 38.6, 23.9)]);

        Assert.Single(clusters);
        Assert.Equal(2, clusters[0].Signals.Count);
    }

    [Fact]
    public void DistantSignalsStayApart()
    {
        var clusters = SignalClusterer.Cluster([Fire("a", 38.1, 23.4), Fire("b", 45.0, 30.0)]);

        Assert.Equal(2, clusters.Count);
    }

    // A storm and a fire in the same place are two events, however close they are.
    [Fact]
    public void DifferentKindsNeverMerge()
    {
        var storm = Fire("s", 38.1, 23.4) with { Kind = SignalKind.SevereStorm };
        var clusters = SignalClusterer.Cluster([Fire("f", 38.1, 23.4), storm]);

        Assert.Equal(2, clusters.Count);
    }

    // Single-link agglomeration, so a chain of detections stays one fire complex even where the two
    // ends are further apart than the radius.
    [Fact]
    public void AChainOfNearbySignalsIsOneCluster()
    {
        var clusters = SignalClusterer.Cluster([
            Fire("a", 38.0, 23.0),
            Fire("b", 39.0, 23.0),
            Fire("c", 40.0, 23.0),
        ]);

        Assert.Single(clusters);
        Assert.Equal(3, clusters[0].Signals.Count);
    }

    [Fact]
    public void UnplacedSignalsAreNotClustered()
    {
        var clusters = SignalClusterer.Cluster([News("n1", "a.com"), News("n2", "b.com")]);

        Assert.Empty(clusters);
    }

    [Fact]
    public void ClusterSpanGrowsWithHowFarItsSignalsSpread()
    {
        var tight = SignalClusterer.Cluster([Fire("a", 38.0, 23.0), Fire("b", 38.05, 23.05)])[0];
        var spread = SignalClusterer.Cluster([Fire("a", 38.0, 23.0), Fire("b", 39.0, 23.0)])[0];

        Assert.True(spread.SpanKilometres > tight.SpanKilometres);
        Assert.True(tight.SpanKilometres >= 60);
    }

    // A hurricane reported as one EONET point is still a hurricane. Framing every extentless cluster
    // the same way puts the camera inside the storm and fills the wall with one blurred cloud.
    [Fact]
    public void AnExtentlessClusterIsFramedAtTheScaleItsKindOccupies()
    {
        var storm = SignalClusterer.Cluster([Fire("s", 20, -140) with { Kind = SignalKind.SevereStorm }])[0];
        var volcano = SignalClusterer.Cluster([Fire("v", 20, -140) with { Kind = SignalKind.Volcano }])[0];

        Assert.Equal(SignalClusterer.MinimumSpanFor(SignalKind.SevereStorm), storm.SpanKilometres);
        Assert.True(storm.SpanKilometres > volcano.SpanKilometres * 5);
    }

    [Fact]
    public void ARealSpreadStillWinsOverTheMinimum()
    {
        var wide = SignalClusterer.Cluster([Fire("a", 38.0, 23.0), Fire("b", 39.2, 23.0)])[0];

        Assert.True(wide.SpanKilometres > SignalClusterer.MinimumSpanFor(SignalKind.Wildfire));
    }

    [Fact]
    public void FresherEventsOutrankOlderOnesOfTheSameKind()
    {
        var fresh = SignalClusterer.Cluster([Fire("a", 10, 10, hoursAgo: 1)])[0];
        var stale = SignalClusterer.Cluster([Fire("b", 40, 40, hoursAgo: 96)])[0];

        Assert.True(BriefingPriority.Score(fresh, 0, Now) > BriefingPriority.Score(stale, 0, Now));
    }

    // Corroboration counts for more than volume: a second independent source says more than a
    // hundred more detections from the one that already reported.
    [Fact]
    public void CorroborationRaisesThePriority()
    {
        var cluster = SignalClusterer.Cluster([Fire("a", 10, 10)])[0];

        Assert.True(BriefingPriority.Score(cluster, 6, Now) > BriefingPriority.Score(cluster, 0, Now));
    }

    // Every instrument feeding this app reports a natural hazard, so without human-caused events
    // ranking above them the watchlist is all weather however good the news fusion is. Reported as
    // "I'd like to see some non weather news as well".
    [Fact]
    public void AHumanCausedEventOutranksAStormAndAnIceberg()
    {
        var news = SignalClusterer.Cluster([Fire("m", 48, 37) with { Kind = SignalKind.ManMade }])[0];
        var storm = SignalClusterer.Cluster([Fire("s", 20, -140) with { Kind = SignalKind.SevereStorm }])[0];
        var ice = SignalClusterer.Cluster([Fire("i", -70, 160) with { Kind = SignalKind.SeaIce }])[0];

        Assert.True(BriefingPriority.Score(news, 0, Now) > BriefingPriority.Score(storm, 0, Now));
        Assert.True(BriefingPriority.Score(news, 0, Now) > BriefingPriority.Score(ice, 0, Now));
    }

    // A corroborated news story has to be able to reach the wall past a single-signal hurricane,
    // or the news half of the app is decorative.
    [Fact]
    public void ACorroboratedNewsStoryOutranksASingleSignalStorm()
    {
        var reported = SignalClusterer.Cluster([Fire("n", 50, 30) with { Kind = SignalKind.ManMade }])[0];
        var storm = SignalClusterer.Cluster([Fire("s", 20, -140) with { Kind = SignalKind.SevereStorm }])[0];

        Assert.True(BriefingPriority.Score(reported, 6, Now) > BriefingPriority.Score(storm, 0, Now));
    }

    // Web-search results are coverage, not observations. Counting them as satellite signals would
    // let the confidence ceiling treat a page of search hits as instrument corroboration.
    [Fact]
    public void WebSearchResultsCountAsCoverageNotAsObservations()
    {
        var web = News("w1", "example.com") with { Source = SignalSource.WebSearch };

        Assert.True(web.IsCoverage);
        Assert.False(Fire("f", 1, 1).IsCoverage);

        var cluster = new SignalCluster
        {
            Signals = [web],
            Latitude = 50,
            Longitude = 30,
            Kind = SignalKind.ManMade,
            NewestUtc = Now,
            SpanKilometres = 300,
        };

        Assert.Equal(0, BriefingSynthesizer.Compose(cluster, [web], new BriefingDraft(), Now).SatelliteSignalCount);
    }

    private static Briefing BriefingOf(SignalKind kind, string headline, string where, params BriefingIncident[] incidents)
    {
        return new Briefing
        {
            Id = $"b:{headline}",
            Headline = headline,
            Synthesis = "s",
            Where = where,
            Latitude = 0,
            Longitude = 0,
            SpanKilometres = 100,
            Kind = kind,
            Confidence = 0.5,
            Agreement = "",
            SuggestedLayerId = "x",
            Publishers = [],
            Incidents = incidents,
            SatelliteSignalCount = 1,
            NewsSignalCount = 0,
            UpdatedUtc = Now,
            Priority = 1,
        };
    }

    [Theory]
    [InlineData(SignalKind.Wildfire, WatchFocus.Nature)]
    [InlineData(SignalKind.SevereStorm, WatchFocus.Nature)]
    [InlineData(SignalKind.Volcano, WatchFocus.Nature)]
    [InlineData(SignalKind.Earthquake, WatchFocus.Nature)]
    [InlineData(SignalKind.Flood, WatchFocus.Nature)]
    [InlineData(SignalKind.SeaIce, WatchFocus.Nature)]
    [InlineData(SignalKind.News, WatchFocus.News)]
    [InlineData(SignalKind.ManMade, WatchFocus.News)]
    public void EveryKindFallsIntoOneOfTheTwoCategories(SignalKind kind, WatchFocus expected)
    {
        Assert.Equal(expected, WatchFocusRules.CategoryOf(kind));
        Assert.True(WatchFocusRules.Matches(WatchFocus.Everything, kind));
    }

    // A category filters rather than ranks, or a storm with a dozen reports outscores the news it
    // was supposed to make room for.
    [Fact]
    public void AChosenCategoryShowsOnlyThatCategory()
    {
        var news = BriefingOf(SignalKind.News, "Bridge opens", "Lisbon") with { Priority = 0.2 };
        var storm = BriefingOf(SignalKind.SevereStorm, "Hurricane", "the Pacific") with { Priority = 9.0 };

        var selected = BriefingPriority.ForFocus([storm, news], WatchFocus.News, null);

        Assert.Equal("Bridge opens", Assert.Single(selected).Headline);
    }

    [Fact]
    public void EverythingIsStillEverything()
    {
        var news = BriefingOf(SignalKind.News, "Bridge opens", "Lisbon") with { Priority = 0.2 };
        var storm = BriefingOf(SignalKind.SevereStorm, "Hurricane", "the Pacific") with { Priority = 9.0 };

        var selected = BriefingPriority.ForFocus([news, storm], WatchFocus.Everything, null);

        Assert.Equal(2, selected.Count);
        Assert.Equal("Hurricane", selected[0].Headline);
    }

    // An empty category is a real answer and is returned empty. Falling back to whatever else was
    // found is how a news list ends up full of weather.
    [Fact]
    public void ACategoryWithNothingInItComesBackEmpty()
    {
        var storm = BriefingOf(SignalKind.SevereStorm, "Hurricane", "the Pacific");

        Assert.Empty(BriefingPriority.ForFocus([storm], WatchFocus.News, null));
    }

    // Someone who says "Ukraine" means that specifically, above the category.
    [Fact]
    public void ANamedTopicLeadsItsCategory()
    {
        var named = BriefingOf(SignalKind.News, "Power cut across Ukraine", "Kyiv") with { Priority = 0.1 };
        var other = BriefingOf(SignalKind.News, "Summit begins", "elsewhere") with { Priority = 5.0 };

        var selected = BriefingPriority.ForFocus([other, named], WatchFocus.News, "Ukraine");

        Assert.Equal("Power cut across Ukraine", selected[0].Headline);
    }

    // A topic keeps its own story even when it falls outside the chosen category.
    [Fact]
    public void ANamedTopicSurvivesTheCategoryFilter()
    {
        var flood = BriefingOf(SignalKind.Flood, "Flooding across Ukraine", "Kyiv");

        Assert.Single(BriefingPriority.ForFocus([flood], WatchFocus.News, "Ukraine"));
    }

    [Fact]
    public void ATopicMatchesOnAnIncidentLabelToo()
    {
        var briefing = BriefingOf(SignalKind.News, "Power cut", "the east",
            new BriefingIncident("Zaporizhzhia substation down", 47.8, 35.1));

        Assert.Single(BriefingPriority.ForFocus([briefing], WatchFocus.Nature, "Zaporizhzhia"));
    }

    [Theory]
    [InlineData("natural disasters please", WatchFocus.Nature)]
    [InlineData("just the weather", WatchFocus.Nature)]
    [InlineData("normal daily news", WatchFocus.News)]
    [InlineData("everything", WatchFocus.Everything)]
    public void SpokenFocusesParse(string said, WatchFocus expected)
    {
        Assert.Equal(expected, WatchFocusRules.Parse(said));
    }

    // A pin in the wrong country discredits the eight beside it, so an incident is kept only where
    // it is a real coordinate near what the briefing is about.
    [Fact]
    public void IncidentsFarFromTheBriefingAreDropped()
    {
        var draft = new BriefingDraft
        {
            Incidents =
            [
                new IncidentDraft { Label = "Substation down", Latitude = 47.8, Longitude = 35.1 },
                new IncidentDraft { Label = "Somewhere in Chile", Latitude = -33.4, Longitude = -70.6 },
                new IncidentDraft { Label = "", Latitude = 47.9, Longitude = 35.2 },
                new IncidentDraft { Label = "Nowhere", Latitude = 0, Longitude = 0 },
            ],
        };

        var incidents = BriefingSynthesizer.ValidIncidents(draft, 47.9, 35.2, span: 300);

        Assert.Single(incidents);
        Assert.Equal("Substation down", incidents[0].Label);
    }

    [Fact]
    public void IncidentsAreDeduplicatedAndCapped()
    {
        var draft = new BriefingDraft
        {
            Incidents = Enumerable.Range(0, 20)
                .Select(i => new IncidentDraft { Label = i < 2 ? "Same place" : $"Place {i}", Latitude = 48 + i * 0.01, Longitude = 35 })
                .ToList(),
        };

        var incidents = BriefingSynthesizer.ValidIncidents(draft, 48, 35, span: 900);

        Assert.True(incidents.Count <= 8);
        Assert.Single(incidents, i => i.Label == "Same place");
    }

    [Fact]
    public void AnEruptionOutranksSeaIceOfTheSameAge()
    {
        var volcano = SignalClusterer.Cluster([Fire("v", 10, 10) with { Kind = SignalKind.Volcano }])[0];
        var ice = SignalClusterer.Cluster([Fire("i", 70, 10) with { Kind = SignalKind.SeaIce }])[0];

        Assert.True(BriefingPriority.Score(volcano, 0, Now) > BriefingPriority.Score(ice, 0, Now));
    }

    // The synthesiser runs one model call per cluster under Task.WhenAll. It must swallow every
    // failure except cancellation, because a single propagating exception there costs every other
    // briefing in the batch its prose — and the wall then keeps showing the placeholder set with
    // nothing on screen to say the model had stopped being asked.
    [Fact]
    public async Task OneFailingSynthesisDoesNotCostTheOthersTheirBriefing()
    {
        var clusters = Enumerable.Range(0, 5)
            .Select(i => SignalClusterer.Cluster([Fire($"f{i}", 10 + i * 20, 10 + i * 20)])[0])
            .ToArray();

        // No AI backend is configured in a unit test, so every one of these takes the failure path.
        // Reaching the assertions at all is the property under test: the batch completed.
        var briefings = await Task.WhenAll(clusters.Select(c =>
            BriefingSynthesizer.SynthesiseAsync(c, [], Now, CancellationToken.None)));

        // A synthesis that fails must still yield a briefing. Dropping is reserved for a model that
        // read the sources and said there is nothing in them, never for a model that never answered.
        Assert.Equal(5, briefings.Length);
        Assert.All(briefings, b => Assert.False(string.IsNullOrWhiteSpace(b!.Synthesis)));
        Assert.All(briefings, b => Assert.False(string.IsNullOrWhiteSpace(b!.Headline)));
    }

    [Fact]
    public async Task CancellationStillPropagatesOutOfASynthesis()
    {
        var cluster = SignalClusterer.Cluster([Fire("a", 38.1, 23.4)])[0];
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => BriefingSynthesizer.SynthesiseAsync(cluster, [], Now, cancelled.Token));
    }

    [Fact]
    public void ComposeFallsBackToTheClusterWhenTheModelSaidNothing()
    {
        var cluster = SignalClusterer.Cluster([Fire("a", 38.1, 23.4)])[0];
        var briefing = BriefingSynthesizer.Compose(cluster, [], new BriefingDraft(), Now);

        Assert.Equal(cluster.Title, briefing.Headline);
        Assert.False(string.IsNullOrWhiteSpace(briefing.Synthesis));
        Assert.False(string.IsNullOrWhiteSpace(briefing.Where));
        Assert.Equal(cluster.Latitude, briefing.Latitude, 4);
    }

    // A model asked for its own confidence is generous. Independent sources are the thing the app
    // can actually count, so they cap what the model is allowed to claim.
    [Fact]
    public void ConfidenceIsCappedByHowManySourcesThereAre()
    {
        var cluster = SignalClusterer.Cluster([Fire("a", 38.1, 23.4)])[0];
        // Vouched for by the model, or they do not count as sources at all.
        var confident = new BriefingDraft { Confidence = 0.99, RelevantReports = [0, 1, 2, 3] };

        var alone = BriefingSynthesizer.Compose(cluster, [], confident, Now);
        var oneReport = BriefingSynthesizer.Compose(cluster, [News("n", "a.com")], confident, Now);
        var wellCovered = BriefingSynthesizer.Compose(
            cluster,
            [News("n1", "a.com"), News("n2", "b.com"), News("n3", "c.com"), News("n4", "d.com")],
            confident,
            Now);

        Assert.Equal(0.65, alone.Confidence, 3);
        Assert.Equal(0.5, oneReport.Confidence, 3);
        Assert.Equal(0.99, wellCovered.Confidence, 3);
    }

    [Fact]
    public void AgreementIsDroppedWhenThereIsOnlyOneSource()
    {
        var cluster = SignalClusterer.Cluster([Fire("a", 38.1, 23.4)])[0];
        var draft = new BriefingDraft { Agreement = "Both outlets say the same thing" };

        Assert.Equal("", BriefingSynthesizer.Compose(cluster, [News("n", "a.com")], draft, Now).Agreement);
    }

    // Instruments beat prose. A model that places the event on the wrong continent must not be able
    // to send the camera there.
    [Fact]
    public void ModelCoordinatesFarFromTheClusterAreIgnored()
    {
        var cluster = SignalClusterer.Cluster([Fire("a", 38.1, 23.4)])[0];
        var wrong = new BriefingDraft { Latitude = -33.9, Longitude = 151.2 };

        var briefing = BriefingSynthesizer.Compose(cluster, [], wrong, Now);

        Assert.Equal(38.1, briefing.Latitude, 2);
        Assert.Equal(23.4, briefing.Longitude, 2);
    }

    [Fact]
    public void ModelCoordinatesInsideTheClusterAreAccepted()
    {
        var cluster = SignalClusterer.Cluster([Fire("a", 38.0, 23.0), Fire("b", 39.0, 23.0)])[0];
        var nudge = new BriefingDraft { Latitude = 38.6, Longitude = 23.1 };

        var briefing = BriefingSynthesizer.Compose(cluster, [], nudge, Now);

        Assert.Equal(38.6, briefing.Latitude, 2);
    }

    // The two weather satellites see one disc each; a storm outside both gets the global default.
    [Theory]
    [InlineData(25, -70, "GOES-East_ABI_GeoColor")]
    [InlineData(22.6, -144.7, "GOES-West_ABI_GeoColor")]
    [InlineData(20, 90, "VIIRS_NOAA20_CorrectedReflectance_TrueColor")]
    public void AStormIsShownByASatelliteThatSeesIt(double latitude, double longitude, string expected)
    {
        Assert.Equal(expected, BriefingSynthesizer.ResolveLayer(SignalKind.SevereStorm, latitude, longitude).Id);
    }

    [Fact]
    public void EverySuggestedLayerCanSeeTheBriefingItWasSuggestedFor()
    {
        foreach (var (latitude, longitude) in new[] { (25.0, -70.0), (22.6, -144.7), (20.0, 90.0), (-33.0, 151.0), (65.0, 25.0) })
        {
            foreach (var kind in Enum.GetValues<SignalKind>())
            {
                var layer = BriefingSynthesizer.ResolveLayer(kind, latitude, longitude);

                Assert.True(layer.Covers(latitude, longitude), $"{layer.Id} cannot see {latitude},{longitude}");
            }
        }
    }

    [Fact]
    public void PublishersAreListedAndCountedOnceEach()
    {
        var cluster = SignalClusterer.Cluster([Fire("a", 38.1, 23.4)])[0];
        var briefing = BriefingSynthesizer.Compose(
            cluster,
            [News("n1", "a.com"), News("n2", "a.com"), News("n3", "b.com")],
            new BriefingDraft { RelevantReports = [0, 1, 2] },
            Now);

        Assert.Equal(2, briefing.Publishers.Count);

        // Two pages of one site are one report.
        Assert.Equal(2, briefing.NewsSignalCount);
    }

    // A cluster built from news alone must not report its articles as satellite observations.
    [Fact]
    public void NewsOnlyClustersCountNoSatelliteSignals()
    {
        var headlines = new[] { News("n1", "a.com"), News("n2", "b.com") };
        var cluster = new SignalCluster
        {
            Signals = headlines,
            Latitude = 41.0,
            Longitude = 29.0,
            Kind = SignalKind.ManMade,
            NewestUtc = Now.AddHours(-1),
            SpanKilometres = 300,
        };

        var briefing = BriefingSynthesizer.Compose(cluster, headlines, new BriefingDraft { RelevantReports = [0, 1] }, Now);

        Assert.Equal(0, briefing.SatelliteSignalCount);
        Assert.Equal("2 reports", briefing.SourceLine);
    }

    [Theory]
    [InlineData(3, 0, "3 satellite signals")]
    [InlineData(1, 0, "1 satellite signal")]
    [InlineData(0, 1, "1 report")]
    [InlineData(2, 4, "2 satellite, 4 reported")]
    public void SourceLineReadsNaturally(int satellite, int news, string expected)
    {
        var briefing = new Briefing
        {
            Id = "x",
            Headline = "h",
            Synthesis = "s",
            Where = "w",
            Latitude = 0,
            Longitude = 0,
            SpanKilometres = 100,
            Kind = SignalKind.News,
            Confidence = 0.5,
            Agreement = "",
            SuggestedLayerId = "x",
            Publishers = [],
            SatelliteSignalCount = satellite,
            NewsSignalCount = news,
            UpdatedUtc = Now,
            Priority = 1,
        };

        Assert.Equal(expected, briefing.SourceLine);
    }
}
