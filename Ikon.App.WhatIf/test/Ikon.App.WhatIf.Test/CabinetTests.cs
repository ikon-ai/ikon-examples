public class CabinetTests
{
    private sealed class Tree : ITree
    {
        public readonly Dictionary<string, (string Text, DateTimeOffset At)> Files = [];
        public DateTimeOffset Now = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public Task<string?> ReadAsync(string path) => Task.FromResult(Files.TryGetValue(path, out var file) ? file.Text : null);

        public Task WriteAsync(string path, string text)
        {
            Files[path] = (text, Now);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string path)
        {
            Files.Remove(path);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<(string Path, DateTimeOffset At)>> ListAsync(string folder) => Task.FromResult<IReadOnlyList<(string, DateTimeOffset)>>([.. Files.Where(f => f.Key.StartsWith(folder + "/", StringComparison.Ordinal)).Select(f => (f.Key, f.Value.At))]);
    }

    private sealed class Clock(Tree tree) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => tree.Now;
    }

    private static Author[] By(Tree tree, params string[] who) => [.. who.Select(w => new Author(w, tree.Now))];

    private static Kept Room(Tree tree, params string[] authors) => new(By(tree, authors), History.Of(Board.Of(Given.Kiosk())));

    [Fact]
    public async Task Deleting_a_person_takes_their_rooms_and_copies_and_nobody_elses()
    {
        var tree = new Tree();
        var cabinet = new Cabinet(tree, new Clock(tree));
        await cabinet.SaveRoomAsync("a", () => Room(tree, "ann", "bob"));
        await cabinet.SaveRoomAsync("b", () => Room(tree, "bob"));
        await cabinet.SendCopyAsync("c", new SentCopy(By(tree, "ann"), Given.Kiosk(), null));
        Assert.NotNull(await cabinet.ReadCopyAsync("c"));
        await cabinet.EraseAsync("ann");
        Assert.Null(await cabinet.ReadRoomAsync("a"));
        Assert.Null(await cabinet.ReadCopyAsync("c"));
        Assert.NotNull(await cabinet.ReadRoomAsync("b"));
        Assert.DoesNotContain(tree.Files.Keys, k => k.StartsWith("people/ann", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_room_that_was_open_then_does_not_write_itself_back()
    {
        var tree = new Tree();
        var cabinet = new Cabinet(tree, new Clock(tree));
        var open = Room(tree, "ann");
        await cabinet.SaveRoomAsync("a", () => open);
        tree.Now = tree.Now.AddMinutes(1);
        await cabinet.EraseAsync("ann");
        Assert.False(await cabinet.SaveRoomAsync("a", () => open));
        Assert.Null(await cabinet.ReadRoomAsync("a"));
        tree.Now = tree.Now.AddMinutes(1);
        Assert.True(await cabinet.SaveRoomAsync("new", () => Room(tree, "ann")));
    }

    [Fact]
    public async Task What_nobody_opens_is_forgotten()
    {
        var tree = new Tree();
        var cabinet = new Cabinet(tree, new Clock(tree));
        await cabinet.SaveRoomAsync("old", () => Room(tree, "ann"));
        await cabinet.SendCopyAsync("used", new SentCopy(By(tree, "ann"), Given.Kiosk(), null));
        tree.Now += Cabinet.Lifetime - TimeSpan.FromDays(1);
        await cabinet.ReadCopyAsync("used");
        tree.Now += TimeSpan.FromDays(2);
        Assert.Equal(1, await cabinet.ForgetOldAsync());
        Assert.NotNull(await cabinet.ReadCopyAsync("used"));
    }

    [Fact]
    public async Task A_copy_goes_when_anybody_whose_words_are_in_it_deletes_their_data()
    {
        var tree = new Tree();
        var cabinet = new Cabinet(tree, new Clock(tree));
        var copy = new SentCopy(By(tree, "ann", "bob"), Given.Kiosk(), null);
        await cabinet.SendCopyAsync("c", copy);
        tree.Now = tree.Now.AddMinutes(1);
        await cabinet.EraseAsync("ann");
        Assert.Null(await cabinet.ReadCopyAsync("c"));

        // Bob still has the room open that Ann's words came from
        Assert.False(await cabinet.SendCopyAsync("d", copy));
        Assert.Null(await cabinet.ReadCopyAsync("d"));
        Assert.DoesNotContain(tree.Files.Keys, k => k.StartsWith("people/ann", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Who_deleted_their_data_before_joining_a_room_does_not_take_it_away()
    {
        var tree = new Tree();
        var cabinet = new Cabinet(tree, new Clock(tree));
        var room = Room(tree, "ann");
        tree.Now = tree.Now.AddMinutes(1);
        await cabinet.EraseAsync("bob");
        tree.Now = tree.Now.AddMinutes(1);
        Assert.True(await cabinet.SaveRoomAsync("a", () => room with { Authors = Author.Join(room.Authors, "bob", tree.Now) }));
        Assert.NotNull(await cabinet.ReadRoomAsync("a"));
        Assert.Equal(room.Authors, Author.Join(room.Authors, "ann", tree.Now));
    }

    [Fact]
    public async Task A_copy_that_is_opened_for_a_year_can_still_be_deleted_by_its_author()
    {
        var tree = new Tree();
        var cabinet = new Cabinet(tree, new Clock(tree));
        await cabinet.SendCopyAsync("c", new SentCopy(By(tree, "ann"), Given.Kiosk(), null));

        for (var month = 0; month < 12; month++)
        {
            tree.Now = tree.Now.AddDays(30);
            Assert.NotNull(await cabinet.ReadCopyAsync("c"));
            await cabinet.ForgetOldAsync();
        }

        await cabinet.EraseAsync("ann");
        Assert.DoesNotContain("copies/c.json", tree.Files.Keys);
    }

    [Fact]
    public void A_list_puts_the_last_used_first_and_forgets_what_is_gone()
    {
        var day = new DateOnly(2027, 5, 1);
        IReadOnlyList<Listed> all = [new("a", "Old name", day.AddDays(-3)), new("b", "Gone", day.AddDays(-91)), new("c", "Still there", day.AddDays(-90))];
        Assert.Equal(["New name", "Still there"], Listed.Put(all, new Listed("a", "New name", day)).Select(m => m.Name));
        Assert.Equal(Listed.Most, Listed.Put(Enumerable.Range(0, 40).Select(i => new Listed($"r{i}", "", day)), new Listed("x", "", day)).Count);
    }

    [Fact]
    public async Task A_sender_who_deletes_while_a_copy_is_being_opened_takes_it_along()
    {
        var tree = new Tree();
        var cabinet = new Cabinet(tree, new Clock(tree));
        await cabinet.SendCopyAsync("c", new SentCopy(By(tree, "ann"), Given.Kiosk(), null));
        tree.Now = tree.Now.AddMinutes(1);
        var copy = (await cabinet.ReadCopyAsync("c"))!;
        await cabinet.EraseAsync("ann");
        tree.Now = tree.Now.AddSeconds(1);
        var room = Kept.From(copy, "bob", tree.Now);
        Assert.False(await cabinet.SaveRoomAsync("a", () => room));
        Assert.Null(await cabinet.ReadRoomAsync("a"));
    }

    [Theory]
    [InlineData("abcdefgh23456789", true)]
    [InlineData("a/b", false)]
    [InlineData("abcdefgh2345/789", false)]
    [InlineData("abcdefgh2345.789", false)]
    [InlineData("ABCDEFGH23456789", false)]
    [InlineData("abcdefghi3456789", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_a_room_that_a_page_made_is_kept(string? room, bool isRoom) => Assert.Equal(isRoom, Cabinet.IsRoom(room));

    [Theory]
    [InlineData(Costly.Question, Allowance.MostQuestions)]
    [InlineData(Costly.Business, Allowance.MostBusinesses)]
    public void A_day_ends_after_its_last_use_and_the_next_begins_anew(Costly what, int most)
    {
        var used = new Allowance(new DateOnly(2027, 1, 1));

        for (var i = 0; i < most; i++)
        {
            (used, var refused) = used.Use(what);
            Assert.Null(refused);
        }

        var (after, reason) = used.Use(what);
        Assert.NotNull(reason);
        Assert.Equal(used, after);
        Assert.Null(used.On(new DateOnly(2027, 1, 2)).Use(what).Refused);
    }
}
