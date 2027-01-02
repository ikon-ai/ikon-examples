using Planet.Feeds;
using Planet.Fusion;

namespace Ikon.App.Planet.Test;

public class BriefingDraftCacheTest
{
    private static readonly DateTimeOffset Now = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);

    private static Signal Fire(string id, double latitude, double longitude)
    {
        return new Signal
        {
            Id = id,
            Source = SignalSource.Eonet,
            Kind = SignalKind.Wildfire,
            Title = "Active fire detection",
            Latitude = latitude,
            Longitude = longitude,
            ObservedUtc = Now.AddHours(-1),
        };
    }

    private static Signal News(string id, string? url)
    {
        return new Signal
        {
            Id = id,
            Source = SignalSource.WebSearch,
            Kind = SignalKind.Wildfire,
            Title = "Fire spreads",
            Latitude = 0,
            Longitude = 0,
            ObservedUtc = Now.AddHours(-1),
            Url = url,
        };
    }

    private static SignalCluster Cluster(params Signal[] signals)
    {
        return new SignalCluster
        {
            Signals = signals,
            Latitude = 34.05,
            Longitude = -118.25,
            Kind = SignalKind.Wildfire,
            NewestUtc = Now,
            SpanKilometres = 40,
        };
    }

    [Fact]
    public void The_same_inputs_produce_the_same_key_and_a_new_detection_a_different_one()
    {
        var cluster = Cluster(Fire("a", 34.0, -118.2), Fire("b", 34.1, -118.3));
        var headlines = new[] { News("n1", "https://example.org/1"), News("n2", null) };

        var key = BriefingDraftCache.KeyFor(cluster, headlines, 8, 14);
        var again = BriefingDraftCache.KeyFor(cluster, headlines, 8, 14);
        var grown = BriefingDraftCache.KeyFor(Cluster(Fire("a", 34.0, -118.2), Fire("b", 34.1, -118.3), Fire("c", 34.2, -118.1)), headlines, 8, 14);
        var reported = BriefingDraftCache.KeyFor(cluster, [.. headlines, News("n3", "https://example.org/3")], 8, 14);

        Assert.Equal(key, again);
        Assert.NotEqual(key, grown);
        Assert.NotEqual(key, reported);
    }

    [Fact]
    public void A_headline_past_what_the_prompt_shows_does_not_change_the_key()
    {
        var cluster = Cluster(Fire("a", 34.0, -118.2));
        var shown = Enumerable.Range(0, 14).Select(i => News($"n{i}", $"https://example.org/{i}")).ToArray();

        var key = BriefingDraftCache.KeyFor(cluster, shown, 8, 14);
        var more = BriefingDraftCache.KeyFor(cluster, [.. shown, News("n99", "https://example.org/99")], 8, 14);

        Assert.Equal(key, more);
    }

    [Fact]
    public void A_draft_is_handed_back_while_fresh_and_forgotten_once_old()
    {
        var cache = new BriefingDraftCache();
        var draft = new BriefingDraft { Headline = "Fire near Los Angeles" };

        cache.Put("k", draft, Now);

        Assert.True(cache.TryGet("k", Now.AddMinutes(90), out var fresh));
        Assert.Same(draft, fresh);
        Assert.False(cache.TryGet("k", Now.AddHours(3), out _));
        Assert.False(cache.TryGet("other", Now, out _));
        Assert.Equal(1, cache.Written);
    }
}
