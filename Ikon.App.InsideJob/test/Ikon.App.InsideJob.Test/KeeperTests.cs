/// <summary>Files in memory. A write can be held back, to see what happens when something else comes in between.</summary>
public sealed class Shelf : IShelf
{
    public ConcurrentDictionary<string, string> Files { get; } = new();

    /// <summary>Writes wait for this when it is set.</summary>
    public TaskCompletionSource? Slow { get; set; }

    public Task<string?> ReadAsync(string path) => Task.FromResult(Files.GetValueOrDefault(path));

    public async Task WriteAsync(string path, string text)
    {
        if (Slow is { } slow)
        {
            await slow.Task;
        }

        Files[path] = text;
    }

    public Task DeleteAsync(string path)
    {
        Files.TryRemove(path, out _);
        return Task.CompletedTask;
    }

    public Task DeleteFolderAsync(string folder)
    {
        foreach (var path in Files.Keys.Where(p => p.StartsWith(folder + "/", StringComparison.Ordinal)))
        {
            Files.TryRemove(path, out _);
        }

        return Task.CompletedTask;
    }
}

public class KeeperTests
{
    private const int Today = 750_000;
    private static readonly DateTimeOffset Noon = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Met Talk = new("test", "Ada", "I am the cleaner", true) { Room = "attic" };

    private static Replay Night(string id = "0123456789abcdef") =>
        new(id, "Mia", TestHouse.Blueprint, 0, [], [], 60, 0, true, []) { By = Keeper.FolderOf("mia") };

    [Fact]
    public async Task Two_pages_of_one_person_do_not_overwrite_each_others_keepsakes()
    {
        var shelf = new Shelf();
        var (bigScreen, phone) = (new Keeper(shelf), new Keeper(shelf));

        // Both pages read before either writes, as two rooms of one person do
        await phone.ReadAsync("mia");
        await bigScreen.ChangeAsync("mia", Noon, k => k.Add(TestHouse.Blueprint));
        var kept = await phone.ChangeAsync("mia", Noon, k => k.Remember(Talk));

        Assert.NotNull(kept);
        Assert.Single(kept.Made);
        Assert.Single(kept.Met);
        Assert.Equal(kept.Made.Count, (await bigScreen.ReadAsync("mia")).Made.Count);
    }

    [Fact]
    public async Task A_talk_that_began_before_a_deletion_is_not_written_after_it_but_a_new_one_is()
    {
        var shelf = new Shelf();
        var keeper = new Keeper(shelf);
        await keeper.ChangeAsync("mia", Noon.AddMinutes(-5), k => k with { Name = "Mia" });
        await keeper.ForgetAsync("mia", Noon);
        Assert.Empty(shelf.Files);

        // The room still runs: the talk that was going on ends, and its words are from before
        Assert.Null(await keeper.ChangeAsync("mia", Noon.AddSeconds(-20), k => k.Remember(Talk)));
        Assert.Null(await keeper.ShareAsync("mia", Noon.AddSeconds(-1), Night(), Today));
        Assert.Empty(shelf.Files);
        Assert.True((await keeper.ReadAsync("mia")).IsEmpty);

        Assert.NotNull(await keeper.ChangeAsync("leo", Noon.AddSeconds(-20), k => k.Remember(Talk)));
        Assert.NotNull(await keeper.ChangeAsync("mia", Noon.AddSeconds(5), k => k.Remember(Talk)));
        Assert.Equal(2, shelf.Files.Count);
    }

    [Fact]
    public async Task What_is_being_written_during_a_deletion_is_deleted_with_the_rest()
    {
        var shelf = new Shelf { Slow = new TaskCompletionSource() };
        var keeper = new Keeper(shelf);
        var writing = keeper.ChangeAsync("mia", Noon.AddSeconds(-1), k => k.Remember(Talk));
        var sharing = keeper.ShareAsync("mia", Noon.AddSeconds(-1), Night(), Today);
        var forgetting = keeper.ForgetAsync("mia", Noon);
        shelf.Slow.SetResult();
        await Task.WhenAll(writing, sharing, forgetting);

        Assert.Empty(shelf.Files);
    }

    [Fact]
    public async Task A_deletion_takes_the_shared_replays_along_and_leaves_other_people_alone()
    {
        var shelf = new Shelf();
        var keeper = new Keeper(shelf);
        var mine = await keeper.ShareAsync("mia", Noon, Night(), Today);
        var theirs = await keeper.ShareAsync("leo", Noon, Night(), Today);
        Assert.NotNull(await keeper.OpenAsync(mine!, Today));

        await keeper.ForgetAsync("mia", Noon.AddSeconds(1));

        Assert.Null(await keeper.OpenAsync(mine!, Today));
        Assert.NotNull(await keeper.OpenAsync(theirs!, Today));
    }

    [Fact]
    public async Task A_shared_replay_names_nobody_but_the_guards_and_whoever_shares_it()
    {
        var (mia, leo) = (Keeper.FolderOf("mia"), Keeper.FolderOf("leo"));
        var night = Night() with
        {
            Lines =
            [
                new ReplayLine(1, "Mia", "I am the cleaner", true) { By = mia },
                new ReplayLine(2, "Ada", "At this hour?", false),
                new ReplayLine(3, "On the phone", "This is the boss", false) { By = leo },
            ],
        };
        var shelf = new Shelf();
        var keeper = new Keeper(shelf);

        var bySneaker = await keeper.OpenAsync((await keeper.ShareAsync("mia", Noon, night, Today))!, Today);
        Assert.Equal("Mia", bySneaker!.Name);
        Assert.Equal(["I am the cleaner", "At this hour?"], bySneaker.Lines.Select(l => l.Words));

        var byFriend = await keeper.OpenAsync((await keeper.ShareAsync("leo", Noon, night, Today))!, Today);
        Assert.Equal(Replay.Anybody, byFriend!.Name);
        Assert.Equal(["At this hour?", "This is the boss"], byFriend.Lines.Select(l => l.Words));

        // Who said what stays on the server: a file or a browser never gets the folders
        Assert.All(shelf.Files.Values, text => Assert.DoesNotContain(mia, text, StringComparison.Ordinal));
        Assert.All(shelf.Files.Values, text => Assert.DoesNotContain(leo, text, StringComparison.Ordinal));
    }

    [Fact]
    public void Somebody_who_deleted_their_data_is_gone_from_the_replay_of_the_night_too()
    {
        var mia = Keeper.FolderOf("mia");
        var night = Night() with { Lines = [new ReplayLine(1, "Mia", "I am the cleaner", true) { By = mia }, new ReplayLine(2, "Ada", "At this hour?", false)] };

        var without = night.Without(mia);
        Assert.Equal(Replay.Anybody, without.Name);
        Assert.Equal(["At this hour?"], without.Lines.Select(l => l.Words));
        Assert.Equal(Replay.Anybody, without.For(mia).Name);

        var job = TestHouse.Job();
        var recorder = new Recorder(job);
        recorder.Say("Mia", "I am the cleaner", 5, mia);
        recorder.Say("Ada", "At this hour?", 0);
        recorder.Forget(mia);
        Assert.Equal(["At this hour?"], recorder.Finish("x", Replay.Anybody).Lines.Select(l => l.Words));
    }

    [Fact]
    public async Task Only_who_shared_a_replay_can_take_it_back()
    {
        var keeper = new Keeper(new Shelf());
        var link = (await keeper.ShareAsync("mia", Noon, Night(), Today))!;

        Assert.False(await keeper.UnshareAsync("leo", link));
        Assert.NotNull(await keeper.OpenAsync(link, Today));
        Assert.True(await keeper.UnshareAsync("mia", link));
        Assert.Null(await keeper.OpenAsync(link, Today));
    }

    [Fact]
    public async Task A_link_reaches_nothing_but_a_replay()
    {
        var shelf = new Shelf();
        var keeper = new Keeper(shelf);
        await keeper.ChangeAsync("mia", Noon, k => k with { Name = "Mia" });

        Assert.Null(await keeper.OpenAsync($"{Keeper.FolderOf("mia")}-../kept", Today));
        Assert.Null(await keeper.OpenAsync("../../kept", Today));
        Assert.False(await keeper.UnshareAsync("mia", $"{Keeper.FolderOf("mia")}-../kept"));
        Assert.Single(shelf.Files);
    }

    [Fact]
    public async Task Opening_a_replay_keeps_it_from_growing_old_and_what_nobody_uses_for_90_days_goes()
    {
        var shelf = new Shelf();
        var keeper = new Keeper(shelf);
        var link = (await keeper.ShareAsync("mia", Noon, Night(), Today))!;
        var path = Assert.Single(shelf.Files.Keys);
        var asShared = shelf.Files[path];

        await keeper.OpenAsync(link, Today);
        Assert.Equal(asShared, shelf.Files[path]);
        await keeper.OpenAsync(link, Today + 30);
        Assert.NotEqual(asShared, shelf.Files[path]);

        (string, DateTimeOffset)[] files = [("people/a/kept.json", Noon.AddDays(-91)), ("people/a/replays/1.json", Noon.AddDays(-89)), ("people/b/replays/2.json", Noon.AddDays(-400))];
        Assert.Equal(["people/a/kept.json", "people/b/replays/2.json"], Keeper.Old(files, Noon));
    }
}

public class PeopleTests
{
    [Fact]
    public void A_guard_repeats_somebodys_words_only_to_those_who_heard_them()
    {
        var said = new Met("test", "Ada", "I am the cleaner", true) { Room = "attic" };

        Assert.True(Keepsakes.MayQuote(said, "attic", people: 3));
        Assert.True(Keepsakes.MayQuote(said, "cellar", people: 1));
        Assert.False(Keepsakes.MayQuote(said, "cellar", people: 2));

        // A talk that was kept before rooms were written down could have been anywhere
        Assert.False(Keepsakes.MayQuote(said with { Room = "" }, "", people: 2));

        var toANewCrew = Keepsakes.Greeting(said, mayQuote: false);
        Assert.NotNull(toANewCrew);
        Assert.DoesNotContain("cleaner", toANewCrew, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_that_was_never_checked_twice_is_not_shown_and_old_files_still_open()
    {
        var old = JsonSerializer.Deserialize<Keepsakes>("""{"Name":"Mia","Met":[{"Building":"test","Guard":"Ada","Said":"Hello","WasBelieved":true}],"Made":[]}""")!;

        Assert.Equal("", old.ShownName);
        Assert.Equal("", Assert.Single(old.Met).Room);
        Assert.Equal("Mia", (old with { IsNameChecked = true }).ShownName);
    }

    [Fact]
    public void The_allowance_is_for_one_person_and_one_day()
    {
        var used = new Allowance(Day: 10);

        for (var i = 0; i < Allowance.Most(Costly.Building); i++)
        {
            Assert.True(used.Has(Costly.Building));
            used = used.Use(Costly.Building);
        }

        Assert.False(used.Has(Costly.Building));
        Assert.True(used.Has(Costly.Talk));
        Assert.False(used.On(10).Has(Costly.Building));
        Assert.True(used.On(11).Has(Costly.Building));
        Assert.Contains($"{Allowance.Most(Costly.Building)}", Allowance.Sentence(Costly.Building), StringComparison.Ordinal);
    }

    [Fact]
    public void A_building_that_is_drawn_during_a_job_waits_for_the_crew()
    {
        Assert.True(Crew.BeginsAtOnce(isUnderWay: false, people: 3, wisherWaitsAtList: false));
        Assert.False(Crew.BeginsAtOnce(isUnderWay: true, people: 3, wisherWaitsAtList: true));
        Assert.False(Crew.BeginsAtOnce(isUnderWay: true, people: 1, wisherWaitsAtList: false));
        Assert.True(Crew.BeginsAtOnce(isUnderWay: true, people: 1, wisherWaitsAtList: true));
    }

    [Fact]
    public void A_guard_chosen_in_another_building_is_not_rung_in_this_one()
    {
        Assert.Equal(1, Crew.Callee(1, guards: 2));
        Assert.Equal(-1, Crew.Callee(2, guards: 2));
        Assert.Equal(-1, Crew.Callee(-1, guards: 2));
    }

    [Fact]
    public void A_ready_name_is_one_that_nobody_in_the_room_has()
    {
        ImmutableList<Person> people = [new(1, Person.Names[0], Role.Sneaker), new(2, "Mia", Role.Map)];
        Assert.Equal(Person.Names[1], Crew.FreeName(people));
    }
}
