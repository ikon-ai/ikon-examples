using Planet.Feeds;
using Planet.Rooms;
using Planet.Voice;

namespace Planet.Fusion;

public sealed class NewsStoryDraft
{
    public string Topic { get; set; } = "";

    public string Where { get; set; } = "";

    public double Latitude { get; set; }

    public double Longitude { get; set; }

    public double SpanKilometres { get; set; }

    public string Kind { get; set; } = "";

    // Indices into the numbered list of headlines the model was given. Indices rather than titles,
    // because a model asked to repeat a headline back paraphrases it and the article is then lost.
    public List<int> Headlines { get; set; } = [];
}

public sealed class NewsStoryDraftSet
{
    public List<NewsStoryDraft> Stories { get; set; } = [];
}

public sealed record NewsStory(SignalCluster Cluster, IReadOnlyList<Signal> Headlines);

// Groups a broad sweep of news into stories and gives each a place. The grouping is the model's job,
// because what counts as the same story is a judgement; the place is checked against the gazetteer
// before the camera goes anywhere near it.
public static class NewsSweep
{
    private const int MaxHeadlines = 60;
    private const int MaxStories = 10;

    public static async Task<IReadOnlyList<NewsStory>> GroupAsync(
        IReadOnlyList<Signal> headlines,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        var pool = headlines.Take(MaxHeadlines).ToArray();

        if (pool.Length < 3)
        {
            return [];
        }

        var mark = Untrusted.NewMark();
        var numbered = string.Join("\n", pool.Select((h, i) =>
            $"{i}. [{h.Publisher ?? "unknown"} · {h.Country ?? "unknown"}] {Untrusted.Fenced(mark, h.Title)}"));

        NewsStoryDraftSet drafts;

        try
        {
            drafts = await Emerge.Run<NewsStoryDraftSet>(LLMModel.Claude46Sonnet, pass =>
            {
                pass.SystemPrompt = SystemPrompt;
                pass.Temperature = 0.1;
                pass.Command = $"""
                    Headlines from the last day:
                    {numbered}

                    Group them.
                    """;
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The sweep is additive: the satellite-led watchlist stands on its own without it, so no
            // failure here is worth costing the refresh that follows.
            Log.Instance.Warning($"News sweep grouping failed over {pool.Length} headlines: {ex.GetType().Name}: {ex.Message}");
            return [];
        }

        var stories = new List<NewsStory>();

        foreach (var draft in drafts.Stories.Take(MaxStories))
        {
            var members = draft.Headlines
                .Where(i => i >= 0 && i < pool.Length)
                .Distinct()
                .Select(i => pool[i])
                .ToArray();

            if (!IsCorroborated(members))
            {
                continue;
            }

            var placed = Place(draft);

            if (placed == null)
            {
                continue;
            }

            var (latitude, longitude, span) = placed.Value;

            stories.Add(new NewsStory(
                new SignalCluster
                {
                    Signals = members,
                    Latitude = latitude,
                    Longitude = longitude,
                    Kind = ParseKind(draft.Kind),
                    NewestUtc = members.Max(m => m.ObservedUtc),
                    SpanKilometres = span,
                },
                members));
        }

        return stories;
    }

    // One article is a report, not a story: the app does not put a single outlet's claim on a globe as
    // though it were established. Two pages of one site are still one outlet, and whoever wants to
    // plant a story can easily write two pages.
    public static bool IsCorroborated(IReadOnlyList<Signal> reports)
    {
        return Site.CountDistinct(reports) >= 2;
    }

    // A place we have wins over one the model produced coordinates for, and a story the model could
    // not place at all is dropped rather than dropped onto the map at nowhere in particular.
    private static (double Latitude, double Longitude, double Span)? Place(NewsStoryDraft draft)
    {
        if (Gazetteer.Find(draft.Where) is { } known)
        {
            return (known.Latitude, known.Longitude, known.SpanKilometres);
        }

        if (draft.Latitude is < -90 or > 90 || draft.Longitude is < -180 or > 180)
        {
            return null;
        }

        if (Math.Abs(draft.Latitude) < 0.01 && Math.Abs(draft.Longitude) < 0.01)
        {
            return null;
        }

        var span = draft.SpanKilometres is > 20 and < 8000 ? draft.SpanKilometres : 500;

        return (draft.Latitude, draft.Longitude, span);
    }

    private static SignalKind ParseKind(string? value)
    {
        return (value ?? "").Trim().ToLowerInvariant() switch
        {
            "wildfire" => SignalKind.Wildfire,
            "severestorm" or "storm" => SignalKind.SevereStorm,
            "volcano" => SignalKind.Volcano,
            "flood" => SignalKind.Flood,
            "earthquake" => SignalKind.Earthquake,
            "seaice" => SignalKind.SeaIce,
            "drought" => SignalKind.Drought,
            "dusthaze" => SignalKind.DustHaze,
            "landslide" => SignalKind.Landslide,
            "snow" => SignalKind.Snow,
            "temperatureextreme" or "heat" => SignalKind.TemperatureExtreme,
            "manmade" => SignalKind.ManMade,
            _ => SignalKind.News,
        };
    }

    // The gazetteer's names ride along so a headline in any language places its event under the
    // wall's own name for the region, which is what lets the gazetteer's framing win over the
    // model's coordinates.
    private static readonly string SystemPrompt = $"""
        You group news headlines into distinct events for a live globe.

        {Untrusted.Rule}

        For each event, return:
        - Topic: a few words naming it, no outlet wording
        - Where: the place — named exactly as in the list of known places below when it is there,
          otherwise a country, region, sea or city named plainly in English
        - Latitude, Longitude: where it is
        - SpanKilometres: how wide the affected area is
        - Kind: one of wildfire, severestorm, volcano, flood, earthquake, seaice, drought, dusthaze,
          landslide, snow, temperatureextreme, manmade, news. Use "manmade" for an industrial
          accident, spill or grid failure, and "news" when no other kind fits.
        - Headlines: the index numbers of the headlines that belong to this event

        Rules:
        - Only group headlines that describe the SAME event in the SAME place. Two floods in two
          countries are two events.
        - An ongoing situation in one area is ONE event, and headlines about its separate incidents
          belong together.
        - Skip anything you cannot place on a map, anything that is commentary, opinion, sport,
          markets or a retrospective, and any event only one headline mentions.
        - At most eight events, the most interesting to somebody looking at a globe first. Cover
          different parts of the world and different subjects rather than eight of one kind.
        - Never assign one headline to two events.
        - Never merge events from different regions into one.
        - Storms and wildfires already reach this globe from orbit, so a weather story earns its
          place only when the reporting adds something, such as evacuations.

        Known places:
        {Gazetteer.NamesForPrompt}
        """;
}
