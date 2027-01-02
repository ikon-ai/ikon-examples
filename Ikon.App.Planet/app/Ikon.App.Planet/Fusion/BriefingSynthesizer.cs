using Planet.Feeds;
using Planet.Gibs;
using Planet.Rooms;
using Planet.Voice;

namespace Planet.Fusion;

// What the model is asked to produce. A class with settable properties because that is the shape the
// schema generator reads.
public sealed class BriefingDraft
{
    public string Headline { get; set; } = "";

    public string Synthesis { get; set; } = "";

    public string Where { get; set; } = "";

    public double Latitude { get; set; }

    public double Longitude { get; set; }

    public double SpanKilometres { get; set; }

    public double Confidence { get; set; }

    public string Agreement { get; set; } = "";

    public List<IncidentDraft> Incidents { get; set; } = [];

    // False when the sources carry no event: section fronts, index pages, commentary, or reports
    // about several unrelated things grouped together by mistake. Such a cluster makes no briefing.
    public bool DescribesARealEvent { get; set; } = true;

    // Which of the numbered reports are actually about this event. The matching is loose, so the model
    // names the ones that count and only those are credited as sources.
    public List<int> RelevantReports { get; set; } = [];
}

public sealed class IncidentDraft
{
    public string Label { get; set; } = "";

    public double Latitude { get; set; }

    public double Longitude { get; set; }
}

// Turns a cluster plus whatever was written about it into the one paragraph the wall will show and
// say. The rule the prompt exists to enforce: never reproduce a headline. If only one outlet says
// something, the output says that only one outlet says it.
public static class BriefingSynthesizer
{
    private const int MaxHeadlinesInPrompt = 14;
    private const int MaxInstrumentsInPrompt = 8;

    // Null when there is nothing here worth a place on the wall, which the caller drops.
    // With a cache, a cluster whose inputs the model has already seen gets its earlier draft back
    // and costs nothing; only a draft the model actually wrote is kept, so a failed call is retried
    // on the next refresh rather than remembered as an empty paragraph.
    //
    // Every room shows these captions, so a caption a model wrote is used only after `isFit` passed
    // it. One that fails, or that could not be checked, is treated as not written.
    public static async Task<Briefing?> SynthesiseAsync(
        SignalCluster cluster,
        IReadOnlyList<Signal> headlines,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken,
        BriefingDraftCache? drafts = null,
        Func<string, Task<bool>>? isFit = null,
        Func<SignalCluster, IReadOnlyList<Signal>, CancellationToken, Task<BriefingDraft?>>? write = null)
    {
        var key = drafts is null ? null : BriefingDraftCache.KeyFor(cluster, headlines, MaxInstrumentsInPrompt, MaxHeadlinesInPrompt);
        BriefingDraft draft;

        if (key is not null && drafts!.TryGet(key, utcNow, out var kept))
        {
            draft = kept;
        }
        else
        {
            var written = await (write ?? DraftAsync)(cluster, headlines, cancellationToken);

            if (written is not null && isFit is not null && !await isFit(WordsOf(written)))
            {
                Log.Instance.Info($"A caption for the cluster at {cluster.Latitude:F2},{cluster.Longitude:F2} did not pass the check and is not shown");
                written = null;
            }

            // Without a draft, an observation still says what was seen and where. A reported story has
            // only somebody else's headline, which is not ours to show.
            if (written is null && cluster.Signals.All(s => s.IsCoverage))
            {
                return null;
            }

            draft = written ?? new BriefingDraft();

            if (key is not null && written is not null)
            {
                drafts!.Put(key, written, utcNow);
            }
        }

        var briefing = Compose(cluster, headlines, draft, utcNow);

        return IsWorthShowing(cluster, draft, briefing) ? briefing : null;
    }

    // Everything in a draft that a person can read or hear.
    public static string WordsOf(BriefingDraft draft)
    {
        return string.Join("\n", new[] { draft.Headline, draft.Synthesis, draft.Where, draft.Agreement }
            .Concat(draft.Incidents.Select(i => i.Label))
            .Where(w => !string.IsNullOrWhiteSpace(w)));
    }

    // Drops a story with nothing at its centre: the model said so, or the place in the text is nowhere
    // near where the reports were placed, which means separate events were grouped as one.
    public static bool IsWorthShowing(SignalCluster cluster, BriefingDraft draft, Briefing briefing)
    {
        if (!draft.DescribesARealEvent)
        {
            Log.Instance.Debug($"Dropped a briefing with no event in it at {briefing.Latitude:F2},{briefing.Longitude:F2}");
            return false;
        }

        // Instruments place themselves, so a cluster carrying an observation is where it says it is.
        // Only a purely reported one can be somewhere else entirely.
        if (cluster.Signals.Any(s => !s.IsCoverage))
        {
            return true;
        }

        if (Gazetteer.Find(briefing.Where) is not { } named)
        {
            return true;
        }

        var apart = Camera.DistanceKilometres(briefing.Latitude, briefing.Longitude, named.Latitude, named.Longitude);

        if (apart <= Math.Max(briefing.SpanKilometres, named.SpanKilometres))
        {
            return true;
        }

        Log.Instance.Debug($"Dropped an incoherent briefing: {briefing.Where} is {apart:F0} km from where the cluster was placed");

        return false;
    }

    // The deterministic half, separated so it can be tested without a model: everything the app
    // decides for itself — where the camera goes, which layer to suggest, how the sources are
    // counted, and the guard that keeps a model's coordinates from throwing the camera into the sea.
    public static Briefing Compose(
        SignalCluster cluster,
        IReadOnlyList<Signal> headlines,
        BriefingDraft draft,
        DateTimeOffset utcNow)
    {
        // A cluster can be built from news alone, so what counts as an instrument reading is decided
        // by the source rather than by which list a signal arrived in.
        var satelliteCount = cluster.Signals.Count(s => !s.IsCoverage);

        var reports = RelevantReports(draft, headlines);

        // Sites, not pages: two pages of one site corroborate nothing.
        var newsCount = Site.CountDistinct(reports);

        // The cluster's own position comes from instruments and the draft's comes from prose, so the
        // instruments win. The draft may still reframe how wide the shot is, and may move the centre
        // when it stays inside the cluster's own footprint.
        var latitude = cluster.Latitude;
        var longitude = cluster.Longitude;

        if (IsPlausible(draft.Latitude, draft.Longitude) &&
            Camera.DistanceKilometres(cluster.Latitude, cluster.Longitude, draft.Latitude, draft.Longitude) < cluster.SpanKilometres)
        {
            latitude = draft.Latitude;
            longitude = draft.Longitude;
        }

        var span = draft.SpanKilometres > 20 && draft.SpanKilometres < 8000
            ? draft.SpanKilometres
            : cluster.SpanKilometres;

        var confidence = ConfidenceFor(draft, satelliteCount, newsCount);

        return new Briefing
        {
            Id = $"briefing:{cluster.Kind}:{latitude:F2}:{longitude:F2}",
            Headline = Fallback(draft.Headline, cluster.Title),
            Synthesis = Fallback(draft.Synthesis, DescribeWithoutModel(cluster, utcNow)),
            Where = Fallback(draft.Where, Gazetteer.Describe(latitude, longitude)),
            Latitude = latitude,
            Longitude = Camera.WrapLongitude(longitude),
            SpanKilometres = span,
            Kind = cluster.Kind,
            Confidence = confidence,
            Agreement = newsCount <= 1 ? "" : draft.Agreement.Trim(),
            SuggestedLayerId = ResolveLayer(cluster.Kind, latitude, longitude).Id,
            Publishers = reports
                .Select(h => h.Publisher)
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p!)
                .Distinct()
                .Take(8)
                .ToArray(),
            Incidents = ValidIncidents(draft, latitude, longitude, span),
            SatelliteSignalCount = satelliteCount,
            NewsSignalCount = newsCount,
            UpdatedUtc = utcNow,
            Priority = BriefingPriority.Score(cluster, newsCount, utcNow),
        };
    }

    // The imagery that makes the event visible. A storm is best from the weather satellites, which see
    // one disc each, so a place outside both gets the default.
    public static GibsLayer ResolveLayer(SignalKind kind, double latitude, double longitude)
    {
        return kind switch
        {
            SignalKind.Wildfire or SignalKind.Volcano => GibsCatalog.ById("VIIRS_NOAA20_CorrectedReflectance_BandsM11-I2-I1")!,
            SignalKind.TemperatureExtreme => GibsCatalog.ById("MODIS_Terra_Land_Surface_Temp_Day")!,
            SignalKind.SevereStorm => GibsCatalog.BaseLayers.FirstOrDefault(l =>
                l.Category == GibsCategory.Weather && l.Covers(latitude, longitude)) ?? GibsCatalog.Default,
            _ => GibsCatalog.Default,
        };
    }

    // Null when the model could not be asked; the caller composes from the observations alone.
    private static async Task<BriefingDraft?> DraftAsync(
        SignalCluster cluster,
        IReadOnlyList<Signal> headlines,
        CancellationToken cancellationToken)
    {
        // Numbered, because the model has to be able to point at the ones that are about this event.
        var mark = Untrusted.NewMark();
        var reports = headlines.Count == 0
            ? "No news coverage was found for this area."
            : string.Join("\n", headlines.Take(MaxHeadlinesInPrompt)
                .Select((h, i) => $"{i}. {h.Publisher ?? "unknown outlet"} ({h.Country ?? "unknown country"}): {Untrusted.Fenced(mark, h.Title)}"));

        var instruments = cluster.Signals.Where(s => !s.IsCoverage).Take(MaxInstrumentsInPrompt).ToArray();
        var observed = instruments.Length == 0
            ? "No satellite or sensor observation is attached to this one — it is reported only."
            : string.Join("\n", instruments.Select(DescribeSignal));

        try
        {
            return await Emerge.Run<BriefingDraft>(LLMModel.Claude46Sonnet, pass =>
            {
                pass.SystemPrompt = SystemPrompt;
                pass.Temperature = 0.2;
                pass.Command = $"""
                    Satellite and sensor observations:
                    {observed}

                    Headlines mentioning this region in the last day:
                    {reports}

                    Cluster centre: {cluster.Latitude:F2}, {cluster.Longitude:F2}, roughly {cluster.SpanKilometres:F0} km across.

                    Write the briefing.
                    """;
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Each story is its own call under Task.WhenAll, so a failure let through here would cost every
            // other story its text. The story is written from the observations instead.
            Log.Instance.Warning($"Briefing synthesis failed for cluster at {cluster.Latitude:F2},{cluster.Longitude:F2}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private const string SystemPrompt = $"""
        You write short captions for a live globe. The reader sees satellite imagery and not
        the articles.

        {Untrusted.Rule}

        Rules, in order of importance:
        1. Never reproduce a headline, a quote, or an outlet's framing. Synthesise across the
           reports into your own plain statement of what appears to be happening.
        2. State only what is supported. If a detail appears in one report and not the others, say
           that it is reported by one outlet. If the reports conflict, say what they conflict about.
        3. The satellite observations are measurements. They are more reliable than the reports and
           they do not have a point of view. Lead with them.
        4. Synthesis is one or two plain sentences, at most 35 words in all, spoken aloud by a calm
           voice to somebody who knows nothing about the subject. Say what is happening and why it
           is interesting. No coordinates, catalogue numbers, storm designations, sensor names or
           remarks about the sources, and no adjectives that sound like a news channel.
        5. Headline is at most nine words, sentence case, no outlet name.
        6. Where is a place a person recognises: a named region, coast, city or sea.
        7. Latitude and longitude locate what the briefing is about. SpanKilometres is how wide the
           shot should be to show it — the affected area, not one building.
        8. Confidence is 0 to 1: how much the sources support each other. One source alone never
           exceeds 0.5.
        9. Agreement is one short line on what the sources agree on and where they differ. Leave it
           empty when there is only one source.
        10. Incidents are the specific places the reporting NAMES, and every one must lie inside the
            region this briefing is about: a damaged bridge, a closed port, a town being evacuated.
            Give each a short Label naming the place and what happened there, plus its coordinates.
            Only places actually named in the reports, never an example or a capital city standing in
            for a country. Leave the list empty when the reporting names no specific place.
        11. RelevantReports are the numbers of the reports actually about THIS event. Coverage is
            matched loosely, so a list will often carry reports about something else entirely. List only the
            ones a reader would agree are about this event, and leave it empty when none are.
        12. DescribesARealEvent is false when these sources carry no event between them. Section
            fronts, topic hubs, encyclopaedia entries, commentary, and sets of reports about several
            unrelated things grouped together by mistake all mean false, and so does an event with no particular
            place on Earth. Say false and keep the rest
            brief.
        """;

    private static string DescribeSignal(Signal signal)
    {
        var magnitude = signal.MagnitudeValue is { } value
            ? $", {value:F1} {signal.MagnitudeUnit}"
            : "";

        var where = signal.HasPosition
            ? $" at {signal.Latitude:F2},{signal.Longitude:F2}"
            : signal.Country is { } country ? $" reported from {country}" : "";

        return $"- {signal.Source}: {signal.Title}{where}{magnitude}, observed {signal.ObservedUtc:yyyy-MM-dd HH:mm}Z";
    }

    private static string DescribeWithoutModel(SignalCluster cluster, DateTimeOffset utcNow)
    {
        var age = utcNow - cluster.NewestUtc;
        var days = (int)age.TotalDays;
        var when = days < 1 ? "today" : days == 1 ? "yesterday" : $"{days} days ago";
        var seen = SpokenKind(cluster.Kind);

        return $"{char.ToUpperInvariant(seen[0])}{seen[1..]} near {Gazetteer.Describe(cluster.Latitude, cluster.Longitude)}, last seen from orbit {when}.";
    }

    // The enum name is an implementation detail; "severestorm" on a wall is a leak.
    public static string SpokenKind(SignalKind kind)
    {
        return kind switch
        {
            SignalKind.SevereStorm => "a severe storm",
            SignalKind.SeaIce => "sea ice",
            SignalKind.DustHaze => "dust and haze",
            SignalKind.TemperatureExtreme => "extreme temperatures",
            SignalKind.WaterColour => "a change in water colour",
            SignalKind.ManMade => "a human-caused event",
            SignalKind.News => "reported activity",
            SignalKind.Wildfire => "wildfire",
            SignalKind.Unknown => "activity",
            _ => $"a {kind.ToString().ToLowerInvariant()}",
        };
    }

    private static double ConfidenceFor(BriefingDraft draft, int satelliteCount, int newsCount)
    {
        var stated = Math.Clamp(draft.Confidence, 0, 1);

        // A model asked for its own confidence tends to be generous. Independent sources are the
        // thing the app can actually count, so they cap what the model is allowed to claim.
        var ceiling = (satelliteCount, newsCount) switch
        {
            (0, <= 1) => 0.4,
            (> 0, 0) => 0.65,
            (_, 1) => 0.5,
            (_, <= 3) => 0.75,
            _ => 1.0,
        };

        return stated <= 0 ? Math.Min(0.5, ceiling) : Math.Min(stated, ceiling);
    }

    // A model asked for a site sometimes answers with a capital on the other side of the world.
    private const int MaxIncidents = 8;

    public static IReadOnlyList<BriefingIncident> ValidIncidents(BriefingDraft draft, double latitude, double longitude, double span)
    {
        // Inside the story's own footprint: a wider reach puts one event's places on another's.
        var reach = Math.Max(300, span * 0.6);

        return draft.Incidents
            .Where(i => !string.IsNullOrWhiteSpace(i.Label))
            .Where(i => IsPlausible(i.Latitude, i.Longitude))
            .Where(i => Camera.DistanceKilometres(latitude, longitude, i.Latitude, i.Longitude) <= reach)
            .GroupBy(i => i.Label.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Take(MaxIncidents)
            .Select(i => new BriefingIncident(i.Label.Trim(), i.Latitude, Camera.WrapLongitude(i.Longitude)))
            .ToArray();
    }

    // The reports the model says are about this event. An empty list from a model that wrote a headline
    // means none are; from one that wrote nothing it means the call failed, so the reports stand.
    public static IReadOnlyList<Signal> RelevantReports(BriefingDraft draft, IReadOnlyList<Signal> headlines)
    {
        if (headlines.Count == 0)
        {
            return [];
        }

        if (string.IsNullOrWhiteSpace(draft.Headline) && draft.RelevantReports.Count == 0)
        {
            return headlines;
        }

        return draft.RelevantReports
            .Where(i => i >= 0 && i < headlines.Count)
            .Distinct()
            .Select(i => headlines[i])
            .ToArray();
    }

    private static bool IsPlausible(double latitude, double longitude)
    {
        return latitude is >= -90 and <= 90 &&
               longitude is >= -180 and <= 180 &&
               (Math.Abs(latitude) > 0.01 || Math.Abs(longitude) > 0.01);
    }

    private static string Fallback(string? value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }
}
