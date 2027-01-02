/// <summary>What is kept about a person and for how long, and that a page that is still open brings nothing back.</summary>
public class KeepingTest
{
    private const string Ann = "ann";
    private const string Bob = "bob";
    private static readonly string One = new('a', 24);
    private static readonly string Two = new('b', 24);
    private static readonly string Three = new('c', 24);

    private readonly Clock _clock = new();
    private readonly Shelf _files;

    public KeepingTest() => _files = new Shelf(_clock);

    private Cards NewCards() => new(_files, _clock);

    private static Card Of(string id, string owner) =>
        new(id, owner, owner, 0, [], new Duel("", new Question("q", Kind.Write, "What?"), Answer.Of($"real words of {owner}"), Answer.Of("made up"), true, 1), 1, 2, "");

    [Fact]
    public async Task AGameThatIsStillOpenKeepsNoCardOfSomebodyWhoDeletedTheirDataElsewhere()
    {
        var satDown = _clock.Now;
        await NewCards().KeepAsync(Of(One, Ann), satDown);
        _clock.Now += TimeSpan.FromMinutes(5);
        await NewCards().EraseAsync(Ann);

        Assert.False(await NewCards().KeepAsync(Of(Two, Ann), satDown));

        Assert.Null(await NewCards().OpenAsync(One));
        Assert.Null(await NewCards().OpenAsync(Two));
        Assert.DoesNotContain(Ann, _files.Everything, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SomebodyWhoSitsDownAgainAfterDeletingCanKeepACard()
    {
        await NewCards().EraseAsync(Ann);
        _clock.Now += TimeSpan.FromSeconds(1);

        Assert.True(await NewCards().KeepAsync(Of(One, Ann), _clock.Now));
        Assert.NotNull(await NewCards().OpenAsync(One));
    }

    [Fact]
    public async Task DeletingLeavesTheCardsOfOthers()
    {
        await NewCards().KeepAsync(Of(One, Ann), _clock.Now);
        await NewCards().KeepAsync(Of(Two, Bob), _clock.Now);

        await NewCards().EraseAsync(Ann);

        Assert.Null(await NewCards().OpenAsync(One));
        Assert.Equal(Bob, (await NewCards().OpenAsync(Two))!.Name);
    }

    [Fact]
    public async Task ACardThatNobodyOpensForNinetyDaysGoesWithItsTraces()
    {
        await NewCards().KeepAsync(Of(One, Ann), _clock.Now);
        await NewCards().KeepAsync(Of(Two, Bob), _clock.Now);
        _clock.Now += TimeSpan.FromDays(60);
        await NewCards().OpenAsync(Two);
        _clock.Now += TimeSpan.FromDays(31);
        await NewCards().KeepAsync(Of(Three, Bob), _clock.Now);

        Assert.Equal(1, await NewCards().ForgetOldAsync());

        Assert.Equal([$"cards/{Two}.json", $"cards/{Three}.json", $"people/{Bob}/{Two}", $"people/{Bob}/{Three}", $"used/{Two}"], _files.Paths);
    }

    [Fact]
    public async Task TheMarkOfADeletionStaysLongerThanARoomDoes()
    {
        await NewCards().EraseAsync(Ann);
        _clock.Now += TimeSpan.FromDays(1);
        await NewCards().ForgetOldAsync();
        Assert.Single(_files.Paths);
        _clock.Now += TimeSpan.FromDays(7);
        await NewCards().ForgetOldAsync();
        Assert.Empty(_files.Paths);
    }

    [Fact]
    public async Task ARoomIsForgottenOnlyWhenNobodyCameBackDuringTheWait()
    {
        var vacancy = new Vacancy(_clock, TimeSpan.FromMinutes(2));
        var first = vacancy.LastsAsync();
        vacancy.Arrive();
        var second = vacancy.LastsAsync();
        _clock.Ring();

        Assert.False(await first);
        Assert.True(await second);
    }

    [Fact]
    public void ADayHasItsGamesAndTheNextDayHasThemAgain()
    {
        var today = new DateOnly(2030, 1, 1);
        var used = new Allowance(today, Allowance.MostGames);

        Assert.NotNull(used.On(today).WhyNotGame());
        Assert.Null((used with { Games = Allowance.MostGames - 1 }).WhyNotGame());
        Assert.Null(used.On(today.AddDays(1)).WhyNotGame());
    }

    /// <summary>A clock that stands still. Its timers end when the test says so.</summary>
    private sealed class Clock : TimeProvider
    {
        private readonly List<Action> _timers = [];

        public DateTimeOffset Now { get; set; } = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _timers.Add(() => callback(state));
            return new Timer();
        }

        public void Ring() => _timers.ForEach(t => t());

        private sealed class Timer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class Shelf(Clock clock) : ITree
    {
        private readonly Dictionary<string, Entry> _entries = [];
        private readonly Dictionary<string, string> _texts = [];

        public IEnumerable<string> Paths => _entries.Keys.Order(StringComparer.Ordinal);

        public string Everything => string.Join('\n', _texts.Values);

        public Task<string?> ReadAsync(string path) => Task.FromResult(_texts.GetValueOrDefault(path));

        public Task WriteAsync(string path, string text)
        {
            (_entries[path], _texts[path]) = (new Entry(path, clock.Now), text);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string path)
        {
            _entries.Remove(path);
            _texts.Remove(path);
            return Task.CompletedTask;
        }

        public async Task DeleteFolderAsync(string folder)
        {
            foreach (var entry in await ListAsync(folder))
            {
                await DeleteAsync(entry.Path);
            }
        }

        public Task<IReadOnlyList<Entry>> ListAsync(string folder) => Task.FromResult<IReadOnlyList<Entry>>([.. _entries.Values.Where(e => e.Path.StartsWith($"{folder}/", StringComparison.Ordinal))]);
    }
}
