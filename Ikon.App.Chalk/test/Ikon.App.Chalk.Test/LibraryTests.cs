namespace Ikon.App.Chalk.Test;

/// <summary>Keeping and deleting: what goes, what stays, and that a board that is still open brings nothing back.</summary>
public sealed class LibraryTests
{
    private const string Author = "author";
    private const string Friend = "friend";

    private readonly Shelves _shelves = new();
    private readonly Voices _voices = new();
    private readonly Clock _clock = new();
    private readonly Library _library;

    public LibraryTests()
    {
        _voices.Now = () => _clock.Now;
        _library = new Library(_shelves, _voices, _clock);
    }

    [Fact]
    public async Task A_lesson_that_is_still_being_written_is_not_kept_after_its_author_deleted_their_data()
    {
        var lesson = Of(Author, "one");
        var began = _clock.Now;
        await SpeakAsync(lesson, "0-say", began);
        _clock.Now += TimeSpan.FromSeconds(5);

        await _library.EraseAsync(Author);
        _clock.Now += TimeSpan.FromSeconds(5);
        await SpeakAsync(lesson, "1-say", began);

        Assert.False(await _library.KeepAsync(lesson, Author, began));
        Assert.Null(await _library.OpenAsync("one"));
        Assert.Empty(_voices.Paths);
    }

    [Fact]
    public async Task What_is_asked_after_deleting_is_kept()
    {
        await _library.EraseAsync(Author);
        _clock.Now += TimeSpan.FromSeconds(1);
        var lesson = Of(Author, "one");
        await SpeakAsync(lesson, "0-say", _clock.Now);

        Assert.True(await _library.KeepAsync(lesson, Author, _clock.Now));
        Assert.NotNull(await _library.OpenAsync("one"));
        Assert.Equal(2, _voices.Paths.Count());
    }

    [Fact]
    public async Task Deleting_takes_a_persons_shelf_and_their_own_lessons_from_everybody()
    {
        await KeepAsync(Of(Author, "mine"), Author, Friend);
        await KeepAsync(Of(Friend, "theirs"), Friend, Author);

        await _library.EraseAsync(Author);

        Assert.Null(await _library.OpenAsync("mine"));
        Assert.Equal([(Friend, "theirs")], _shelves.Rows);
        Assert.All(_voices.Paths, path => Assert.StartsWith(Of(Friend, "theirs").Folder, path, StringComparison.Ordinal));
        Assert.NotEmpty(_voices.Paths);
    }

    [Fact]
    public async Task A_friend_who_forgets_a_lesson_leaves_it_to_the_others()
    {
        await KeepAsync(Of(Author, "one"), Author, Friend);

        await _library.ForgetAsync(Friend, "one");

        Assert.Equal([(Author, "one")], _shelves.Rows);
        Assert.NotEmpty(_voices.Paths);
    }

    [Fact]
    public async Task The_voices_of_a_lesson_go_with_whoever_forgets_it_last()
    {
        await KeepAsync(Of(Author, "one"), Friend);

        await _library.ForgetAsync(Friend, "one");

        Assert.Empty(_voices.Paths);
    }

    [Fact]
    public async Task An_author_deletes_a_lesson_for_everybody_and_an_open_board_cannot_keep_it_again()
    {
        var lesson = Of(Author, "one");
        await KeepAsync(lesson, Author, Friend);
        var opened = _clock.Now;

        await _library.ForgetAsync(Author, "one");

        Assert.Empty(_shelves.Rows);
        Assert.Empty(_voices.Paths);
        await SpeakAsync(lesson, "later", opened);
        Assert.False(await _library.KeepAsync(lesson, Friend, opened));
        Assert.Empty(_shelves.Rows);
        Assert.Empty(_voices.Paths);
    }

    [Fact]
    public async Task Only_what_nobody_has_opened_for_90_days_is_deleted()
    {
        await KeepAsync(Of(Author, "old"), Author);
        await KeepAsync(Of(Author, "opened"), Author);
        _clock.Now += TimeSpan.FromDays(60);
        await _library.OpenAsync("opened");
        _clock.Now += TimeSpan.FromDays(31);

        Assert.Equal(1, await _library.ForgetOldAsync());

        Assert.Equal([(Author, "opened")], _shelves.Rows);
        Assert.All(_voices.Paths, path => Assert.StartsWith(Of(Author, "opened").Folder, path, StringComparison.Ordinal));
        Assert.NotEmpty(_voices.Paths);
    }

    [Fact]
    public async Task Voices_without_a_lesson_go_after_a_day()
    {
        await SpeakAsync(Of(Author, "broken"), "0-say", _clock.Now);
        _clock.Now += TimeSpan.FromHours(20);
        await SpeakAsync(Of(Author, "now"), "0-say", _clock.Now);
        _clock.Now += TimeSpan.FromHours(5);

        await _library.ForgetOldAsync();

        Assert.All(_voices.Paths, path => Assert.StartsWith(Of(Author, "now").Folder, path, StringComparison.Ordinal));
        Assert.Equal(2, _voices.Paths.Count());
    }

    [Fact]
    public void A_day_of_questions_has_an_end_and_the_next_day_starts_afresh()
    {
        var today = new DateOnly(2026, 1, 1);
        var used = new Allowance(today, Lessons: Allowance.MostLessons - 1);

        Assert.Null(used.On(today).WhyNotLesson());
        used = used with { Lessons = Allowance.MostLessons, Questions = Allowance.MostQuestions };
        Assert.NotNull(used.On(today).WhyNotLesson());
        Assert.NotNull(used.On(today).WhyNotQuestion());
        Assert.Null(used.On(today.AddDays(1)).WhyNotLesson());
        Assert.Null(used.On(today.AddDays(1)).WhyNotQuestion());
    }

    private static Lesson Of(string author, string id) => new(id, $"{Library.FolderOf(author)}/{id}", "Why?", "en", Steps.Levels[1], "", "", [new Step("orbit", "Look.")]);

    private Task SpeakAsync(Lesson lesson, string name, DateTimeOffset since) => _library.KeepVoiceAsync($"{lesson.Folder}/{name}", [1], "{}", since);

    private async Task KeepAsync(Lesson lesson, params string[] people)
    {
        await SpeakAsync(lesson, "0-say", _clock.Now);

        foreach (var who in people)
        {
            Assert.True(await _library.KeepAsync(lesson, who, _clock.Now));
        }

        _clock.Now += TimeSpan.FromSeconds(1);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Voices : IVoices
    {
        private readonly ConcurrentDictionary<string, DateTimeOffset> _files = new();

        public IEnumerable<string> Paths => _files.Keys;

        public Func<DateTimeOffset> Now { get; set; } = () => default;

        public Task WriteAsync(string path, byte[] bytes, string type) => Done(() => _files[path] = Now());

        public Task DeleteAsync(string path) => Done(() => _files.TryRemove(path, out _));

        public Task DeleteFolderAsync(string folder) => Done(() =>
        {
            foreach (var path in _files.Keys.Where(p => IsInside(p, folder)))
            {
                _files.TryRemove(path, out _);
            }
        });

        public Task<IReadOnlyList<(string Path, DateTimeOffset At)>> ListAsync(string folder) =>
            Task.FromResult<IReadOnlyList<(string, DateTimeOffset)>>([.. _files.Where(f => IsInside(f.Key, folder)).Select(f => (f.Key, f.Value))]);
    }

    /// <summary>The tables in memory.</summary>
    private sealed class Shelves : IShelves
    {
        private readonly Dictionary<(string Who, string Id), (Lesson Lesson, DateTimeOffset UsedAt)> _rows = [];
        private readonly Dictionary<string, DateTimeOffset> _gone = [];

        public IEnumerable<(string Who, string Id)> Rows => _rows.Keys;

        public Task<Lesson?> FindAsync(string id) => Task.FromResult(_rows.Where(r => r.Key.Id == id).Select(r => r.Value.Lesson).FirstOrDefault());

        public Task PutAsync(string userId, Lesson lesson, DateTimeOffset at) => Done(() => _rows[(userId, lesson.Id)] = (lesson, at));

        public Task TakeAsync(string userId, string id) => Done(() => _rows.Remove((userId, id)));

        public Task ClearAsync(string userId) => Done(() => Remove(r => r.Key.Who == userId));

        public Task TakeAllAsync(string folder) => Done(() => Remove(r => IsInside(r.Value.Lesson.Folder, folder)));

        public Task<bool> IsKeptAsync(string id) => Task.FromResult(_rows.Keys.Any(r => r.Id == id));

        public Task UseAsync(string id, DateTimeOffset at) => Done(() =>
        {
            foreach (var key in _rows.Keys.Where(r => r.Id == id).ToList())
            {
                _rows[key] = (_rows[key].Lesson, at);
            }
        });

        public Task<int> TakeUnusedAsync(DateTimeOffset since)
        {
            var ids = _rows.Where(r => r.Value.UsedAt < since).Select(r => r.Key.Id).Distinct().Count();
            Remove(r => r.Value.UsedAt < since);
            return Task.FromResult(ids);
        }

        public Task<IReadOnlyList<string>> FoldersAsync() => Task.FromResult<IReadOnlyList<string>>([.. _rows.Values.Select(r => r.Lesson.Folder)]);

        public Task MarkGoneAsync(string folder, DateTimeOffset at) => Done(() => _gone[folder] = at);

        public Task<bool> IsGoneAsync(string folder, DateTimeOffset since) => Task.FromResult(_gone.Any(g => g.Value >= since && IsInside(folder, g.Key)));

        public Task DropMarksAsync(DateTimeOffset before) => Done(() =>
        {
            foreach (var folder in _gone.Where(g => g.Value < before).Select(g => g.Key).ToList())
            {
                _gone.Remove(folder);
            }
        });

        private void Remove(Func<KeyValuePair<(string Who, string Id), (Lesson Lesson, DateTimeOffset UsedAt)>, bool> which)
        {
            foreach (var key in _rows.Where(which).Select(r => r.Key).ToList())
            {
                _rows.Remove(key);
            }
        }
    }

    private static bool IsInside(string path, string folder) => path == folder || path.StartsWith($"{folder}/", StringComparison.Ordinal);

    private static Task Done(Action change)
    {
        change();
        return Task.CompletedTask;
    }
}
