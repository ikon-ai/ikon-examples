namespace Ikon.App.GoodPlan.Test;

/// <summary>Taking back and deleting: what goes, what stays, and that a game that goes on brings nothing back.</summary>
public sealed class GalleryTests
{
    private const string Host = "host";
    private const string Friend = "friend";
    private static readonly string One = new('a', 24);
    private static readonly string Two = new('b', 24);

    private readonly Shelf _words = new();
    private readonly Shelf _pictures = new();
    private readonly Clock _clock = new();

    public GalleryTests() => _words.Now = _pictures.Now = () => _clock.Now;

    private Gallery NewGallery() => new(_words, _pictures, _clock);

    [Fact]
    public async Task A_game_does_not_write_back_what_a_friend_deleted_elsewhere()
    {
        var game = NewGallery();
        var album = Of(One, Comic("h", Host), Comic("f", Friend)) with { Winners = [new Winner(Friend, "Kim"), new Winner(Host, "Ann")] };
        await game.KeepAsync(album);
        await DrawAsync(game, One, "h", "f");

        await NewGallery().EraseAsync(Friend);
        var left = await game.KeepAsync(album);

        Assert.Equal(["h"], left!.Stories.Select(s => s.Id));
        Assert.Equal(["Ann"], left.Winners.Select(w => w.Name));
        Assert.Equivalent(left, await NewGallery().ReadAsync(One));
        Assert.Equal([$"albums/{One}/h/1.jpg"], _pictures.Paths);
        Assert.False(await game.KeepFileAsync($"albums/{One}/f/2.jpg", [1], "image/jpeg"));
        Assert.DoesNotContain(_words.Paths, p => p.StartsWith($"people/{Friend}/", StringComparison.Ordinal));
        Assert.DoesNotContain("Kim", _words.Everything, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_game_does_not_write_back_an_album_whose_host_deleted_their_data_elsewhere()
    {
        var game = NewGallery();
        var album = Of(One, Comic("h", Host), Comic("f", Friend));
        await game.KeepAsync(album);
        await DrawAsync(game, One, "h", "f");

        await NewGallery().EraseAsync(Host);

        Assert.Null(await game.KeepAsync(album));
        Assert.Null(await NewGallery().ReadAsync(One));
        Assert.Empty(_pictures.Paths);
    }

    [Fact]
    public async Task What_is_made_after_deleting_stays()
    {
        var game = NewGallery();
        var before = Comic("before", Friend);
        await game.KeepAsync(Of(One, Comic("h", Host), before));
        await game.EraseAsync(Friend);
        await game.EraseAsync(Host);
        _clock.Now += TimeSpan.FromMinutes(1);

        var left = await game.KeepAsync(Of(Two, Comic("new", Host), Comic("after", Friend)));

        Assert.Equal(["new", "after"], left!.Stories.Select(s => s.Id));
    }

    [Fact]
    public async Task A_comic_that_was_taken_back_stays_away_when_the_album_grows()
    {
        var game = NewGallery();
        await game.KeepAsync(Of(One, Comic("h", Host), Comic("f", Friend)));
        await DrawAsync(game, One, "h", "f");

        var seen = await NewGallery().RemoveAsync(One, "f", Friend);
        var left = await game.KeepAsync(Of(One, Comic("h", Host), Comic("f", Friend), Comic("next", Friend)));

        Assert.Equal(["h"], seen!.Stories.Select(s => s.Id));
        Assert.Equal(["h", "next"], left!.Stories.Select(s => s.Id));
        Assert.Equal([$"albums/{One}/h/1.jpg"], _pictures.Paths);
    }

    [Fact]
    public async Task A_game_goes_on_in_an_album_whose_only_comic_was_taken_back()
    {
        var game = NewGallery();
        await game.KeepAsync(Of(One, Comic("f", Friend)));
        await NewGallery().RemoveAsync(One, "f", Friend);
        Assert.Null(await NewGallery().ReadAsync(One));

        var left = await game.KeepAsync(Of(One, Comic("f", Friend), Comic("next", Friend)));

        Assert.Equal(["next"], left!.Stories.Select(s => s.Id));
        Assert.True(await game.KeepFileAsync($"albums/{One}/next/1.jpg", [1], "image/jpeg"));
    }

    [Fact]
    public async Task Only_the_host_and_the_one_who_made_a_comic_can_take_it_out()
    {
        var gallery = NewGallery();
        await gallery.KeepAsync(Of(One, Comic("h", Host), Comic("f", Friend)));

        Assert.Null(await gallery.RemoveAsync(One, "f", "somebody"));
        Assert.Null(await gallery.RemoveAsync(One, "h", Friend));
        Assert.Equal(2, (await gallery.ReadAsync(One))!.Stories.Count);
        Assert.Equal(["h"], (await gallery.RemoveAsync(One, "f", Host))!.Stories.Select(s => s.Id));
    }

    [Fact]
    public async Task An_album_that_was_deleted_during_its_game_does_not_come_back()
    {
        var game = NewGallery();
        await game.KeepAsync(Of(One, Comic("h", Host)));
        await NewGallery().DeleteAsync(One);

        Assert.Null(await game.KeepAsync(Of(One, Comic("h", Host), Comic("more", Host))));
        Assert.Null(await NewGallery().ReadAsync(One));
    }

    [Fact]
    public async Task A_picture_that_is_being_written_while_its_comic_is_removed_goes_too()
    {
        var gallery = NewGallery();
        var writing = _pictures.Hold();
        var late = gallery.KeepFileAsync($"albums/{One}/f/1.jpg", [1], "image/jpeg");
        await gallery.DropAsync(One, "f");
        writing.SetResult();

        Assert.False(await late);
        Assert.Empty(_pictures.Paths);
    }

    [Fact]
    public async Task Deleting_takes_the_characters_a_person_described()
    {
        var gallery = NewGallery();
        await gallery.KeepFileAsync($"heroes/{Friend}/x.jpg", [1], "image/jpeg");
        await gallery.KeepFileAsync($"heroes/{Host}/y.jpg", [1], "image/jpeg");

        await gallery.EraseAsync(Friend);

        Assert.Equal([$"heroes/{Host}/y.jpg"], _pictures.Paths);
    }

    [Fact]
    public async Task Deleting_takes_the_pictures_of_the_situations_a_person_wrote_and_the_rest_go_after_a_week()
    {
        var gallery = NewGallery();
        var (mine, theirs) = (new Situation(Situation.IdOf(Friend, "x"), "Mine", By: "Friend"), new Situation(Situation.IdOf(Host, "y"), "Theirs", By: "Host"));
        await gallery.KeepFileAsync(mine.Path, [1], "image/jpeg");
        await gallery.KeepFileAsync(theirs.Path, [1], "image/jpeg");

        await gallery.EraseAsync(Friend);
        Assert.Equal([theirs.Path], _pictures.Paths);

        _clock.Now += TimeSpan.FromDays(6);
        await gallery.ForgetOldAsync();
        Assert.Equal([theirs.Path], _pictures.Paths);

        _clock.Now += TimeSpan.FromDays(2);
        await gallery.ForgetOldAsync();
        Assert.Empty(_pictures.Paths);
    }

    [Fact]
    public async Task An_album_is_read_from_the_game_only_when_its_turn_to_be_written_has_come()
    {
        var gallery = NewGallery();
        var order = new List<string>();
        Task<Album?>? second = null;

        // The second writer asks while the first one writes. What it writes is the game as it is after that
        await gallery.KeepAsync(() =>
        {
            second = gallery.KeepAsync(() =>
            {
                order.Add("second");
                return Of(One, Comic("h", Host) with { Title = "With its late picture" });
            });
            order.Add("first");
            return Of(One, Comic("h", Host));
        });
        await second!;

        Assert.Equal(["first", "second"], order);
        Assert.Equal("With its late picture", (await gallery.ReadAsync(One))!.Stories[0].Title);
    }

    [Fact]
    public async Task Only_what_nobody_has_used_for_90_days_is_deleted()
    {
        var gallery = NewGallery();
        await gallery.KeepAsync(Of(One, Comic("h", Host)));
        await gallery.KeepAsync(Of(Two, Comic("f", Friend)));
        await DrawAsync(gallery, One, "h");
        await DrawAsync(gallery, Two, "f");
        await gallery.KeepFileAsync($"heroes/{Host}/x.jpg", [1], "image/jpeg");
        await gallery.KeepFileAsync($"heroes/{Friend}/y.jpg", [1], "image/jpeg");
        _clock.Now += TimeSpan.FromDays(60);
        await gallery.UsedAsync(Two);
        await gallery.UsedAsync(Friend);
        _clock.Now += TimeSpan.FromDays(31);

        Assert.Equal(1, await NewGallery().ForgetOldAsync());

        Assert.Null(await gallery.ReadAsync(One));
        Assert.NotNull(await gallery.ReadAsync(Two));
        Assert.Equal([$"albums/{Two}/f/1.jpg", $"heroes/{Friend}/y.jpg"], _pictures.Paths);
    }

    [Fact]
    public async Task Pictures_of_a_game_that_nobody_finished_go_after_a_day()
    {
        await DrawAsync(NewGallery(), One, "h");
        _clock.Now += TimeSpan.FromHours(20);
        await DrawAsync(NewGallery(), Two, "f");
        _clock.Now += TimeSpan.FromHours(5);

        await NewGallery().ForgetOldAsync();

        Assert.Equal([$"albums/{Two}/f/1.jpg"], _pictures.Paths);
    }

    private static async Task DrawAsync(Gallery gallery, string album, params string[] comics)
    {
        foreach (var comic in comics)
        {
            await gallery.KeepFileAsync($"{Album.FolderOf(album, comic)}/1.jpg", [1], "image/jpeg");
        }
    }

    private Album Of(string id, params Story[] stories) => new(id, Host, stories, _clock.Now);

    private Story Comic(string id, string who) => new(id, who, who, new Hero("a penguin", "", ""), new Line("A plan"), "A cow is on the roof.") { At = _clock.Now };

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Files in memory. The clock of the test says when they were written.</summary>
    private sealed class Shelf : ITree
    {
        private readonly ConcurrentDictionary<string, (string Text, DateTimeOffset At)> _files = new();
        private TaskCompletionSource? _held;

        public IEnumerable<string> Paths => _files.Keys.Order(StringComparer.Ordinal);

        public string Everything => string.Join('\n', _files.Values.Select(f => f.Text));

        public Func<DateTimeOffset> Now { get; set; } = () => default;

        /// <summary>Makes the writes from now on wait.</summary>
        public TaskCompletionSource Hold() => _held = new TaskCompletionSource();

        public Task<string?> ReadAsync(string path) => Task.FromResult(_files.TryGetValue(path, out var file) ? file.Text : null);

        public Task WriteAsync(string path, string text)
        {
            _files[path] = (text, Now());
            return Task.CompletedTask;
        }

        public async Task WriteAsync(string path, byte[] bytes, string type)
        {
            await (_held?.Task ?? Task.CompletedTask);
            _files[path] = ("", Now());
        }

        public Task DeleteAsync(string path)
        {
            _files.TryRemove(path, out _);
            return Task.CompletedTask;
        }

        public Task DeleteFolderAsync(string folder)
        {
            foreach (var path in _files.Keys.Where(p => p.StartsWith($"{folder}/", StringComparison.Ordinal)))
            {
                _files.TryRemove(path, out _);
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Entry>> ListAsync(string folder) =>
            Task.FromResult<IReadOnlyList<Entry>>([.. _files.Where(f => f.Key.StartsWith($"{folder}/", StringComparison.Ordinal)).Select(f => new Entry(f.Key, f.Value.At))]);
    }
}
