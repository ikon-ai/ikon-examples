/// <summary>Deleting: what goes, what stays, and that nothing comes back.</summary>
public sealed class CabinetTests
{
    private const string Maker = "maker";
    private const string Friend = "friend";

    private readonly Shelf _words = new();
    private readonly Shelf _pictures = new();
    private readonly Clock _clock = new();

    private Cabinet NewCabinet() => new(_words, _pictures, _clock);

    [Fact]
    public async Task An_open_room_does_not_write_back_what_its_maker_deleted_elsewhere()
    {
        var room = await OpenAsync("p1", notes: [Said(Friend, "Lovely")]);
        await room.Cabinet.KeepPictureAsync("p1", "photo.jpg", [1], "image/jpeg");
        await room.Cabinet.PublishAsync(ShopPage.Of("page1", room.Project!));
        room.Project = room.Project! with { PageId = "page1" };
        await room.SaveAsync();

        await NewCabinet().EraseAsync(Maker);
        await room.Cabinet.KeepPictureAsync("p1", "late.jpg", [1], "image/jpeg");
        await room.SaveAsync();
        await room.Cabinet.KeepPictureAsync("p1", "later.jpg", [1], "image/jpeg");

        Assert.Null(room.Project);
        Assert.Empty(_pictures.Paths);
        Assert.DoesNotContain(_words.Paths, p => p.StartsWith("projects/", StringComparison.Ordinal) || p.StartsWith("pages/", StringComparison.Ordinal) || p.StartsWith($"people/{Maker}/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_open_room_does_not_write_back_what_a_friend_deleted_elsewhere()
    {
        var room = await OpenAsync("p1", notes: [Said(Friend, "Lovely"), Said(Maker, "Thanks")], picks: [Friend, Maker]);

        await NewCabinet().EraseAsync(Friend);
        await room.SaveAsync();

        foreach (var project in new[] { room.Project!, (await NewCabinet().ReadAsync("room"))! })
        {
            Assert.Equal(["Thanks"], project.Notes.Select(n => n.Text));
            Assert.Equal([Maker], project.Picks[PieceId.Hero]);
        }
    }

    [Fact]
    public async Task What_is_made_after_deleting_stays()
    {
        var room = await OpenAsync("p1", notes: [Said(Friend, "Before")]);
        await room.Cabinet.EraseAsync(Friend);
        _clock.Now += TimeSpan.FromSeconds(1);
        room.Project = room.Project!.Say(Said(Friend, "After"));
        await room.SaveAsync();
        Assert.Equal(["After"], room.Project!.Notes.Select(n => n.Text));

        await room.Cabinet.EraseAsync(Maker);
        await room.SaveAsync();
        _clock.Now += TimeSpan.FromSeconds(1);

        // Also in a room that opens later and hasn't seen the deletion yet
        room = new Room(NewCabinet(), "room") { Project = Start("p2") };
        await room.SaveAsync();

        Assert.Equal("p2", (await NewCabinet().ReadAsync("room"))?.Id);
    }

    [Fact]
    public async Task A_picture_that_is_being_written_while_its_campaign_is_deleted_goes_too()
    {
        var cabinet = NewCabinet();
        var writing = _pictures.Hold();
        var late = cabinet.KeepPictureAsync("p1", "scene.jpg", [1], "image/jpeg");
        await cabinet.DropPicturesAsync("p1");
        writing.SetResult();

        Assert.Null(await late);
        Assert.Empty(_pictures.Paths);
    }

    [Fact]
    public async Task Only_what_nobody_has_opened_for_90_days_is_deleted()
    {
        await OpenAsync("p1", room: "forgotten");
        await OpenAsync("p2", room: "opened");
        await OpenAsync("p3", room: "visited", pageId: "page3");
        _clock.Now += TimeSpan.FromDays(60);
        await NewCabinet().UsedAsync("opened");
        await NewCabinet().UsedAsync("page3");
        _clock.Now += TimeSpan.FromDays(31);

        Assert.Equal(1, await NewCabinet().ForgetOldAsync());
        Assert.Equal(["projects/opened.json", "projects/visited.json"], _words.Paths.Where(p => p.StartsWith("projects/", StringComparison.Ordinal)).Order());
        Assert.DoesNotContain($"people/{Maker}/forgotten", _words.Paths);
    }

    [Fact]
    public void A_shop_page_holds_neither_the_photo_nor_what_the_maker_told()
    {
        var campaign = Some.Campaign() with { Told = ["My cellar is damp"] };
        var text = JsonSerializer.Serialize(ShopPage.Of("page", Project.Of("the-project", Maker, campaign, [], default)));

        Assert.Contains("cutout.png", text, StringComparison.Ordinal);
        Assert.DoesNotContain("photo.jpg", text, StringComparison.Ordinal);
        Assert.DoesNotContain("damp", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Maker, text, StringComparison.Ordinal);
        Assert.DoesNotContain("the-project", text, StringComparison.Ordinal);
        Assert.DoesNotContain($"{Slot.FilmOne} in en", text, StringComparison.Ordinal);
    }

    private Note Said(string who, string text) => new(text, PieceId.Hero, who, who, text, _clock.Now);

    private Project Start(string id) => Project.Of(id, Maker, Some.Campaign(), [], _clock.Now);

    private async Task<Room> OpenAsync(string id, string room = "room", IReadOnlyList<Note>? notes = null, IReadOnlyList<string>? picks = null, string pageId = "")
    {
        var open = new Room(NewCabinet(), room) { Project = Start(id) with { Notes = notes ?? [], PageId = pageId, Picks = new Dictionary<PieceId, IReadOnlyList<string>> { [PieceId.Hero] = picks ?? [] } } };
        await open.SaveAsync();

        foreach (var who in new[] { Maker, Friend })
        {
            await open.Cabinet.MarkAsync(who, room);
        }

        _clock.Now += TimeSpan.FromSeconds(1);
        return open;
    }

    /// <summary>A room that somebody has open: it holds the campaign in memory and writes it after each change.</summary>
    private sealed class Room(Cabinet cabinet, string name)
    {
        public Cabinet Cabinet => cabinet;

        public Project? Project { get; set; }

        public Task SaveAsync() => cabinet.SaveAsync(name, change => Project = Project is { } now ? change(now) : null);
    }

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

        public IEnumerable<string> Paths => _files.Keys;

        public Func<DateTimeOffset> Now { get; set; } = () => default;

        /// <summary>Makes the next write wait.</summary>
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

    public CabinetTests() => _words.Now = _pictures.Now = () => _clock.Now;
}
