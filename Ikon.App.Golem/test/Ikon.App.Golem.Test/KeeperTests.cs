public class KeeperTests
{
    private const string Picture = "data:image/webp;base64,UklGRhIAAABXRUJQVlA4TAYAAAAvAAAAAAfQ//73v/+BiOh/AAA=";

    private readonly Shelf _shelf = new();
    private readonly Reader _reader = new();
    private readonly Clock _clock = new();
    private readonly Keeper _keeper;

    // Small pictures, which are drawn quickly
    private const int Side = 8;

    public KeeperTests() => _keeper = new Keeper(_shelf, _reader, _clock, Side);

    private static Figure Pirate(string id = "pirate") => Figure.Raw with
    {
        Id = id,
        Name = "Captain Purl",
        Asked = "my boss Martti, who drinks at lunch",
        Nature = "A retired pirate who knits and fears moths",
        VoiceHow = "Gravelly and slow",
        Greeting = "Ahoy, pass the wool",
        Picture = Picture,
        Talk = [new Line(Speaker.Figure, "Ahoy, pass the wool"), new Line(Speaker.Person, "I live at Harbour Street")],
    };

    private async Task<string> ShareAsync(string userId, Figure figure)
    {
        Assert.True(await _keeper.AddAsync(userId, figure, _clock.Now));
        var shared = await _keeper.ShareAsync(userId, figure);
        return Assert.IsType<string>(shared.Key);
    }

    [Fact]
    public async Task A_link_opens_the_figure_without_its_makers_words()
    {
        var key = await ShareAsync("sam", Pirate());
        var met = await _keeper.VisitAsync(key);
        var json = JsonSerializer.Serialize(met);

        Assert.Equal("Captain Purl", met!.Name);
        Assert.DoesNotContain("Martti", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Harbour", json, StringComparison.Ordinal);
        Assert.DoesNotContain("base64", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_a_link_opens_was_read_first_word_for_word()
    {
        var key = await ShareAsync("sam", Pirate());
        var met = (await _keeper.VisitAsync(key))!;
        var read = Assert.Single(_reader.Read);

        foreach (var text in new[] { met.Name, met.Nature, met.VoiceHow, met.Greeting, met.Face }.Concat(met.Parts))
        {
            Assert.Contains(text, read, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_figure_that_is_not_fine_gets_no_link()
    {
        _reader.Verdict = false;
        await _keeper.AddAsync("sam", Pirate(), _clock.Now);

        var shared = await _keeper.ShareAsync("sam", Pirate());

        Assert.Null(shared.Key);
        Assert.Equal(Keeper.NotForSharing, shared.WhyNot);
        Assert.Equal(0, _shelf.Links);
    }

    [Fact]
    public async Task A_figure_that_nobody_could_read_gets_no_link()
    {
        _reader.IsBroken = true;
        await _keeper.AddAsync("sam", Pirate(), _clock.Now);

        var shared = await _keeper.ShareAsync("sam", Pirate());

        Assert.Null(shared.Key);
        Assert.Equal(Keeper.NotChecked, shared.WhyNot);
        Assert.Equal(0, _shelf.Links);
    }

    [Theory]
    [InlineData("Call me on 040 123 4567")]
    [InlineData("Write to purl@example.com")]
    public async Task A_figure_with_an_address_in_it_gets_no_link(string nature)
    {
        var figure = Pirate() with { Nature = nature };
        await _keeper.AddAsync("sam", figure, _clock.Now);

        Assert.Equal(Keeper.NotForSharing, (await _keeper.ShareAsync("sam", figure)).WhyNot);
        Assert.Empty(_reader.Read);
    }

    [Fact]
    public async Task The_picture_that_is_checked_is_drawn_from_the_clay_whatever_the_browser_sent()
    {
        var hat = "hat head drum #223366 at=0,1.2,0 size=0,.4,0 r=.3,.2";
        await _keeper.AddAsync("sam", Pirate(), _clock.Now);

        Assert.NotNull((await _keeper.ShareAsync("sam", Pirate())).Key);
        Assert.NotNull((await _keeper.ShareAsync("sam", Pirate() with { Picture = "", Name = "No picture" })).Key);
        Assert.NotNull((await _keeper.ShareAsync("sam", Pirate() with { Parts = [.. Figure.Raw.Parts, hat] })).Key);

        var drawn = Portrait.Png(Portrait.Draw(Figure.Raw, Side));
        Assert.Equal(drawn, _reader.Seen[0]);
        Assert.Equal(drawn, _reader.Seen[1]);
        Assert.Equal(Portrait.Png(Portrait.Draw(Figure.Raw with { Parts = [.. Figure.Raw.Parts, hat] }, Side)), _reader.Seen[2]);
        Assert.NotEqual(drawn, _reader.Seen[2]);
    }

    [Fact]
    public async Task A_figure_that_carries_a_sentence_of_its_maker_gets_no_link()
    {
        var figure = Pirate() with
        {
            Asked = "Make my boss Martti Virtanen from Harbour Street, who drinks at lunch and shouts at us",
            Nature = "A pirate. He is Martti Virtanen from Harbour Street, who drinks at lunch and shouts.",
        };
        await _keeper.AddAsync("sam", figure, _clock.Now);

        Assert.Equal(Keeper.NotForSharing, (await _keeper.ShareAsync("sam", figure)).WhyNot);
        Assert.Equal(Keeper.NotForSharing, (await _keeper.ShareAsync("sam", figure with { Nature = "A pirate", Greeting = figure.Nature })).WhyNot);
        Assert.Empty(_reader.Read);
        Assert.Equal(0, _shelf.Links);

        // A figure is what was asked for, so a few words of the wish in its character are no reason
        Assert.NotNull((await _keeper.ShareAsync("sam", figure with { Nature = "A pirate who drinks at lunch and knits" })).Key);
    }

    [Fact]
    public async Task Sharing_the_same_figure_again_gives_the_same_link_and_reads_it_once()
    {
        var key = await ShareAsync("sam", Pirate());

        Assert.Equal(key, (await _keeper.ShareAsync("sam", Pirate())).Key);
        Assert.Single(_reader.Read);

        var changed = await _keeper.ShareAsync("sam", Pirate() with { Name = "Captain Plain" });
        Assert.NotEqual(key, changed.Key);
        Assert.Equal(2, _reader.Read.Count);
        Assert.Equal("Captain Purl", (await _keeper.VisitAsync(key))!.Name);
    }

    [Fact]
    public async Task Two_links_of_one_person_have_nothing_in_common()
    {
        var first = await ShareAsync("sam", Pirate("a"));
        var second = await ShareAsync("sam", Pirate("b") with { Name = "Other" });

        Assert.Equal(32, first.Length);
        Assert.NotEqual(first[..8], second[..8]);
    }

    [Fact]
    public async Task Removing_a_figure_ends_its_links_at_once()
    {
        var key = await ShareAsync("sam", Pirate());
        var other = await ShareAsync("sam", Pirate("parrot"));

        await _keeper.RemoveAsync("sam", "pirate");

        Assert.Null(await _keeper.VisitAsync(key));
        Assert.False(await _keeper.IsLinkedAsync(key));
        Assert.NotNull(await _keeper.VisitAsync(other));
    }

    [Fact]
    public async Task Stopping_ends_the_links_and_keeps_the_figure()
    {
        var key = await ShareAsync("sam", Pirate());

        await _keeper.UnlinkAsync("sam", "pirate");

        Assert.Null(await _keeper.VisitAsync(key));
        Assert.Single(await _keeper.ArriveAsync("sam"));
    }

    [Fact]
    public async Task A_figure_that_was_removed_while_it_was_read_gets_no_link()
    {
        await _keeper.AddAsync("sam", Pirate(), _clock.Now);
        _reader.WhileReading = () => _keeper.RemoveAsync("sam", "pirate");

        var shared = await _keeper.ShareAsync("sam", Pirate());

        Assert.Single(_reader.Read);
        Assert.Null(shared.Key);
        Assert.Equal(Keeper.Gone, shared.WhyNot);
        Assert.Equal(0, _shelf.Links);
    }

    [Fact]
    public async Task A_link_that_outlived_its_figure_opens_nothing()
    {
        var key = await ShareAsync("sam", Pirate());
        await _shelf.LinkAsync("0123456789abcdef0123456789abcdef", "sam", "gone", "print", Pirate("gone"), _clock.Now);

        Assert.Null(await _keeper.VisitAsync("0123456789abcdef0123456789abcdef"));
        Assert.False(await _keeper.IsLinkedAsync("0123456789abcdef0123456789abcdef"));
        Assert.NotNull(await _keeper.VisitAsync(key));
    }

    [Fact]
    public async Task Two_changes_that_overlap_both_hold()
    {
        await _keeper.AddAsync("sam", Pirate(), _clock.Now);
        var saving = new TaskCompletionSource();
        _shelf.WhileChanging = () => saving.Task;

        var clay = _keeper.ChangeAsync("sam", "pirate", f => f with { Parts = ["hat head ball #223366 at=0,1,0"] });
        var picture = _keeper.ChangeAsync("sam", "pirate", f => f with { Picture = "new" });
        var talk = _keeper.ChangeAsync("sam", "pirate", f => f.Heard(Speaker.Person, "Hello"));
        saving.SetResult();
        await Task.WhenAll(clay, picture, talk);

        var kept = Assert.Single(await _keeper.ArriveAsync("sam"));
        Assert.Equal(["hat head ball #223366 at=0,1,0"], kept.Parts);
        Assert.Equal("new", kept.Picture);
        Assert.Equal("Hello", kept.Talk[^1].Words);
        Assert.Equal(kept, await talk);
    }

    [Fact]
    public async Task Deleting_ones_data_ends_ones_links_and_leaves_what_others_have()
    {
        var key = await ShareAsync("sam", Pirate());
        var copy = (await _keeper.VisitAsync(key))!;
        await _keeper.AddAsync("kim", copy, _clock.Now);
        var kims = await ShareAsync("kim", Pirate("owl"));

        await _keeper.ForgetAsync("sam");

        Assert.Empty(await _keeper.ArriveAsync("sam"));
        Assert.Null(await _keeper.VisitAsync(key));
        Assert.Equal(2, (await _keeper.ArriveAsync("kim")).Count);
        Assert.NotNull(await _keeper.VisitAsync(kims));
    }

    [Fact]
    public async Task What_was_under_way_when_the_data_was_deleted_does_not_come_back()
    {
        var begun = _clock.Now;
        await _keeper.AddAsync("sam", Pirate(), begun);
        await _keeper.ForgetAsync("sam");

        Assert.Null(await _keeper.ChangeAsync("sam", "pirate", f => f with { Name = "Late" }));
        Assert.False(await _keeper.AddAsync("sam", Pirate("late"), begun));
        Assert.Empty(await _keeper.ArriveAsync("sam"));

        _clock.Now += TimeSpan.FromSeconds(1);
        Assert.True(await _keeper.AddAsync("sam", Pirate("new"), _clock.Now));
    }

    [Fact]
    public async Task What_another_instance_was_modelling_when_the_account_was_deleted_is_not_kept()
    {
        // An account is deleted in an instance that is nobody's, while the person's own goes on modelling
        var theirs = new Keeper(_shelf, _reader, _clock, Side);
        var begun = _clock.Now;
        _clock.Now += TimeSpan.FromSeconds(20);
        await _keeper.ForgetAsync("sam");
        _clock.Now += TimeSpan.FromSeconds(20);

        Assert.False(await theirs.AddAsync("sam", Pirate(), begun));
        Assert.Empty(await theirs.ArriveAsync("sam"));
        Assert.True(await theirs.AddAsync("kim", Pirate(), begun));

        // The mark is needed for as long as something could be under way, and no longer
        _clock.Now += TimeSpan.FromDays(2);
        await _keeper.ForgetUnusedAsync();
        Assert.True(await theirs.AddAsync("sam", Pirate(), begun));
    }

    [Fact]
    public async Task A_day_has_an_end_for_each_person_alone()
    {
        for (var i = 0; i < Allowance.Most(Use.Talk); i++)
        {
            Assert.Null(await _keeper.UseAsync("sam", Use.Talk));
        }

        Assert.Equal(Allowance.Enough(Use.Talk), await _keeper.UseAsync("sam", Use.Talk));
        Assert.True(await _keeper.IsEnoughAsync("sam", Use.Talk));
        Assert.Null(await _keeper.UseAsync("sam", Use.Make));
        Assert.Null(await _keeper.UseAsync("kim", Use.Talk));

        _clock.Now += TimeSpan.FromDays(1);
        Assert.Null(await _keeper.UseAsync("sam", Use.Talk));
    }

    [Fact]
    public async Task Deleting_ones_data_does_not_give_the_day_back()
    {
        for (var i = 0; i < Allowance.Most(Use.Make); i++)
        {
            await _keeper.UseAsync("sam", Use.Make);
        }

        await _keeper.ForgetAsync("sam");

        Assert.NotNull(await _keeper.UseAsync("sam", Use.Make));
    }

    [Fact]
    public async Task Links_are_counted_and_a_link_that_is_there_costs_nothing()
    {
        await _keeper.AddAsync("sam", Pirate(), _clock.Now);

        for (var i = 0; i < Allowance.Most(Use.Share); i++)
        {
            Assert.NotNull((await _keeper.ShareAsync("sam", Pirate() with { Name = $"Purl {i}" })).Key);
        }

        Assert.Equal(Allowance.Enough(Use.Share), (await _keeper.ShareAsync("sam", Pirate() with { Name = "One more" })).WhyNot);
        Assert.NotNull((await _keeper.ShareAsync("sam", Pirate() with { Name = "Purl 0" })).Key);
        Assert.Equal(Allowance.Most(Use.Share), _reader.Read.Count);
    }

    [Fact]
    public async Task What_nobody_used_for_ninety_days_is_deleted()
    {
        var left = await ShareAsync("sam", Pirate());
        var visited = await ShareAsync("kim", Pirate("owl"));

        _clock.Now += TimeSpan.FromDays(60);
        await _keeper.ArriveAsync("kim");
        await _keeper.VisitAsync(visited);
        _clock.Now += TimeSpan.FromDays(31);

        Assert.Equal((1, 1), await _keeper.ForgetUnusedAsync());
        Assert.Null(await _keeper.VisitAsync(left));
        Assert.NotNull(await _keeper.VisitAsync(visited));
        Assert.Single(await _keeper.ArriveAsync("kim"));
    }

    [Fact]
    public async Task A_link_ends_when_its_maker_stays_away_however_often_it_is_opened()
    {
        var key = await ShareAsync("sam", Pirate());

        _clock.Now += TimeSpan.FromDays(89);
        await _keeper.VisitAsync(key);
        _clock.Now += TimeSpan.FromDays(2);
        await _keeper.ForgetUnusedAsync();

        Assert.Null(await _keeper.VisitAsync(key));
    }

    [Fact]
    public async Task A_shelf_takes_sixteen_figures()
    {
        for (var i = 0; i < Keeper.Most; i++)
        {
            Assert.True(await _keeper.AddAsync("sam", Pirate($"f{i}"), _clock.Now));
        }

        Assert.False(await _keeper.AddAsync("sam", Pirate("one-more"), _clock.Now));
        Assert.True(await _keeper.AddAsync("kim", Pirate("one-more"), _clock.Now));
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("0123456789abcdef01234567-0123456789abcdef")]
    [InlineData("")]
    public async Task Only_a_key_opens_anything(string key) => Assert.Null(await _keeper.VisitAsync(key));
}
