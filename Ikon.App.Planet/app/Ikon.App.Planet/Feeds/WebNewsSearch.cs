namespace Planet.Feeds;

// What the news searches of one refresh found. `WasRead` is false when every search failed: that is
// the search being down, which is a different thing from a day without news.
public sealed record Sweep(IReadOnlyList<Signal> Reports, bool WasRead);

// Finds the news, which satellites can't see, with the platform's own web search.
public static class WebNewsSearch
{
    // Each query names a situation rather than asking for news in general. A broad query returns ten
    // results about ten different things, which cannot corroborate each other and so make no story.
    private static readonly string[] NewsSweeps =
    [
        "biggest world news story today",
        "major space launch or mission news this week",
        "major infrastructure project opened or damaged this week",
        "archaeology or science discovery announced this week",
        "major industrial accident or power outage this week",
        "world summit or election result this week",
    ];

    private static readonly string[] NatureSweeps =
    [
        "major storm, flood or wildfire today evacuations",
        "volcano eruption or earthquake this week",
    ];

    // Ten per query: the grouping needs several outlets on one event before it calls it a story.
    private const int ResultsPerQuery = 10;

    // Both categories every time, and always the same queries: the stories are shared by every room, so
    // nothing a visitor chose or said may steer what is searched for.
    public static IReadOnlyList<string> Queries()
    {
        return NewsSweeps.Concat(NatureSweeps).ToArray();
    }

    // `search` answers null for a search that failed. Tests pass their own.
    public static async Task<Sweep> SweepAsync(
        DateTimeOffset utcNow,
        CancellationToken cancellationToken,
        Func<string, DateTimeOffset, Task<IReadOnlyList<Signal>?>>? search = null)
    {
        var results = await Task.WhenAll(Queries().Select(query => (search ?? TrySearchAsync)(query, utcNow)));
        cancellationToken.ThrowIfCancellationRequested();

        return new Sweep(
            results.SelectMany(r => r ?? []).DistinctBy(s => s.Url).ToArray(),
            WasRead: results.Any(r => r != null));
    }

    // A failed search counts as one that found nothing.
    public static async Task<IReadOnlyList<Signal>> SearchAsync(string query, DateTimeOffset utcNow)
    {
        return await TrySearchAsync(query, utcNow) ?? [];
    }

    // Null when the search failed.
    public static async Task<IReadOnlyList<Signal>?> TrySearchAsync(string query, DateTimeOffset utcNow)
    {
        try
        {
            var results = await WebSearcher.SearchAsync(query, maxResults: ResultsPerQuery);

            return results
                .Where(r => !string.IsNullOrWhiteSpace(r.Title))
                // A section front is about the right subject and reports nothing.
                .Where(r => ArticleUrl.IsArticle(r.Url))
                .Select(r => new Signal
                {
                    Id = $"web:{r.Url}",
                    Source = SignalSource.WebSearch,
                    Kind = SignalKind.News,
                    Title = r.Title.Trim(),
                    Latitude = 0,
                    Longitude = 0,
                    HasPosition = false,
                    // Web results carry no publication time that can be trusted, so they lean on the
                    // query's own recency.
                    ObservedUtc = utcNow,
                    Url = r.Url,
                    Publisher = PublisherOf(r.Url),
                    Detail = r.Content,
                })
                .ToArray();
        }
        catch (Exception ex)
        {
            // One failed search is not worth losing the others. The query is not logged: some name a
            // place the app chose, and none is needed to see that searching fails.
            Log.Instance.Warning($"A news search failed: {ex.GetType().Name}");
            return null;
        }
    }

    private static string? PublisherOf(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var parsed)
            ? parsed.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? parsed.Host[4..] : parsed.Host
            : null;
    }
}
