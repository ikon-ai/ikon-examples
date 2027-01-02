using System.Text.Json;
using System.Text.Json.Serialization;
using Planet.Feeds;
using Planet.Voice;

namespace Planet.Fusion;

// The day's stories as every room shows them. One room at a time fetches and writes them, and all
// rooms read them from the database, so a thousand visitors cost one refresh and not a thousand.
// Nothing in an edition comes from a visitor: no room's words, subject or settings go into it.
public static class EditionRules
{
    // Each refresh is about a dozen searches and as many model calls, and none of these events moves
    // faster than this.
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(30);

    // After a day with no visitor the stored stories are old. A new visitor is not shown them as today's
    // news, and waits a moment for today's satellite events instead.
    public static readonly TimeSpan ShownFor = TimeSpan.FromHours(24);

    // How long one room may take over a refresh before another may try. A refresh takes well under a
    // minute. A refresh that failed leaves its claim standing, so this is also how long until the next try.
    public static readonly TimeSpan ClaimFor = TimeSpan.FromMinutes(4);

    // How often this room reads the edition while another room is refreshing it, so that the new stories show here soon.
    public static readonly TimeSpan PollWhileDue = TimeSpan.FromSeconds(3);

    public static readonly TimeSpan PollOtherwise = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static bool IsDue(DateTimeOffset refreshedUtc, DateTimeOffset utcNow)
    {
        return utcNow - refreshedUtc >= RefreshEvery;
    }

    public static bool MayShow(DateTimeOffset writtenUtc, DateTimeOffset utcNow)
    {
        return utcNow - writtenUtc < ShownFor;
    }

    // The edition to write when NASA's events could not be read but the news was: the news just
    // written, and beside it the stored stories about satellite events, which would otherwise be lost
    // to every room until the next refresh. A stored event stays only while it is no older than an
    // edition may be shown, and not when a story just written is about the same event.
    public static IReadOnlyList<Briefing> WithStoredEvents(IReadOnlyList<Briefing> written, IReadOnlyList<Briefing> stored, DateTimeOffset utcNow)
    {
        var kept = stored.Where(s => s.SatelliteSignalCount > 0
                                     && MayShow(s.UpdatedUtc, utcNow)
                                     && !written.Any(w => w.Id == s.Id || IsAbout(w, s)));

        return [.. written, .. kept];
    }

    // The same rule that makes a report coverage of an observed event (SignalCluster.IsCoveredBy).
    private static bool IsAbout(Briefing story, Briefing observed)
    {
        return WatchFocusRules.CategoryOf(story.Kind) == WatchFocusRules.CategoryOf(observed.Kind)
               && Camera.DistanceKilometres(observed.Latitude, observed.Longitude, story.Latitude, story.Longitude) < Math.Max(400, story.SpanKilometres);
    }

    public static string ToJson(IReadOnlyList<Briefing> stories)
    {
        return JsonSerializer.Serialize(stories, Json);
    }

    public static IReadOnlyList<Briefing> StoriesFromJson(string? json)
    {
        return string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<Briefing>>(json, Json) ?? [];
    }

    public static string ToJson(IReadOnlyList<KeptDraft> drafts)
    {
        return JsonSerializer.Serialize(drafts, Json);
    }

    public static IReadOnlyList<KeptDraft> DraftsFromJson(string? json)
    {
        return string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<KeptDraft>>(json, Json) ?? [];
    }
}
