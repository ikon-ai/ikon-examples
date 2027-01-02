using Planet.Feeds;

namespace Planet.Test;

public class SweepBreadthTest
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    private static Signal Report(string url) => new()
    {
        Id = $"web:{url}",
        Source = SignalSource.WebSearch,
        Kind = SignalKind.News,
        Title = "A report",
        Latitude = 0,
        Longitude = 0,
        HasPosition = false,
        ObservedUtc = Now,
        Url = url,
    };

    // The stories are shared by every room, so the sweep covers both categories every time.
    [Fact]
    public void BothCategoriesAreSwept()
    {
        var queries = WebNewsSearch.Queries();

        Assert.Contains(queries, q => q.Contains("storm", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(queries, q => q.Contains("news", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(queries.Count, queries.Distinct().Count());
    }

    // The refresh writes nothing when the news was not read. Taken for a day without news, a search
    // that is down would be saved as a complete edition and every room would lose its news.
    [Fact]
    public async Task TheNewsWasNotReadWhenEverySearchFailed()
    {
        var sweep = await WebNewsSearch.SweepAsync(Now, CancellationToken.None, (_, _) => Task.FromResult<IReadOnlyList<Signal>?>(null));

        Assert.False(sweep.WasRead);
        Assert.Empty(sweep.Reports);
    }

    [Fact]
    public async Task OneSearchThatAnsweredIsTheNewsRead()
    {
        var first = WebNewsSearch.Queries()[0];

        var sweep = await WebNewsSearch.SweepAsync(Now, CancellationToken.None, (query, _) =>
            Task.FromResult<IReadOnlyList<Signal>?>(query == first ? [Report("https://a.example/1")] : null));

        Assert.True(sweep.WasRead);
        Assert.Single(sweep.Reports);
    }

    // Searches that answered and found nothing are a quiet day, and the edition is written.
    [Fact]
    public async Task ADayWithoutNewsIsStillRead()
    {
        var sweep = await WebNewsSearch.SweepAsync(Now, CancellationToken.None, (_, _) => Task.FromResult<IReadOnlyList<Signal>?>([]));

        Assert.True(sweep.WasRead);
        Assert.Empty(sweep.Reports);
    }
}
