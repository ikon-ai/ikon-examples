public sealed class KeeperTests
{
    private const string Mia = "mia";
    private const string Leo = "leo";

    private readonly Shelf _shelf = new();
    private readonly Reader _reader = new();
    private readonly Clock _clock = new();
    private readonly Keeper _keeper;

    public KeeperTests() => _keeper = new Keeper(_shelf, _reader, _clock);

    private static Cheat Made(string id = "a", string words = "make the giant look like my boss", bool on = true) => new(id, "Giant", words, "g.say('Boo');", on);

    private async Task<string> LinkAsync(string userId, params Cheat[] cheats) => (await _keeper.ShareAsync(userId, cheats)).Key ?? throw new InvalidOperationException("No link");

    [Fact]
    public async Task ALinkOpensTheCheatsThatWereOnWithoutAWordOfTheirMaker()
    {
        var key = await LinkAsync(Mia, Made(), Made("off", on: false));

        var world = await _keeper.VisitAsync(key);
        Assert.Equal(["a"], world!.Select(c => c.Id));
        Assert.DoesNotContain("boss", JsonSerializer.Serialize(world), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheReaderGetsTheWishToo() => Assert.Equal("make the giant look like my boss", (await Reading(Made()))[0].Words);

    private async Task<IReadOnlyList<Cheat>> Reading(params Cheat[] cheats)
    {
        await _keeper.ShareAsync(Mia, cheats);
        return Assert.Single(_reader.Read);
    }

    [Fact]
    public async Task WhatTheReaderRefusesGetsNoLink()
    {
        _reader.Fine = false;

        Assert.Equal(new Shared(null, Keeper.NotForSharing), await _keeper.ShareAsync(Mia, [Made()]));
        Assert.Equal(0, _shelf.Links);
    }

    [Fact]
    public async Task WhatNobodyCouldReadGetsNoLink()
    {
        _reader.IsDown = true;

        Assert.Equal(new Shared(null, Keeper.NotChecked), await _keeper.ShareAsync(Mia, [Made()]));
        Assert.Equal(0, _shelf.Links);
    }

    [Fact]
    public async Task TheSameWorldIsReadOnceAndKeepsItsLink()
    {
        var key = await LinkAsync(Mia, Made());

        Assert.Equal(key, await LinkAsync(Mia, Made()));
        Assert.Single(_reader.Read);
        Assert.NotEqual(key, await LinkAsync(Leo, Made()));
    }

    [Fact]
    public async Task AWorldWithNothingOnHasNoLinkAndCostsNothing()
    {
        Assert.Equal(Keeper.NothingOn, (await _keeper.ShareAsync(Mia, [Made(on: false)])).WhyNot);
        Assert.Empty(_reader.Read);
    }

    [Fact]
    public async Task StoppingClosesEveryLinkOfThatPersonOnly()
    {
        var (mine, theirs) = (await LinkAsync(Mia, Made()), await LinkAsync(Leo, Made("b")));
        await _keeper.ChangeAsync(Mia, _clock.Now, _ => [Made()]);

        await _keeper.StopSharingAsync(Mia);

        Assert.Null(await _keeper.VisitAsync(mine));
        Assert.NotNull(await _keeper.VisitAsync(theirs));
        Assert.Single(await _keeper.WorldAsync(Mia));
    }

    [Fact]
    public async Task ForgettingTakesTheWorldAndTheLinksOfThatPersonOnly()
    {
        var (mine, theirs) = (await LinkAsync(Mia, Made()), await LinkAsync(Leo, Made("b")));
        await _keeper.ChangeAsync(Mia, _clock.Now, _ => [Made()]);
        await _keeper.ChangeAsync(Leo, _clock.Now, _ => [Made("b")]);

        await _keeper.ForgetAsync(Mia);

        Assert.Empty(await _keeper.WorldAsync(Mia));
        Assert.Null(await _keeper.VisitAsync(mine));
        Assert.Single(await _keeper.WorldAsync(Leo));
        Assert.NotNull(await _keeper.VisitAsync(theirs));
    }

    [Fact]
    public async Task ACheatAskedForBeforeADeletionIsNotKeptAfterItButANewOneIs()
    {
        var asked = _clock.Now;
        _clock.Now += TimeSpan.FromSeconds(5);
        await _keeper.ForgetAsync(Mia);
        _clock.Now += TimeSpan.FromSeconds(5);

        Assert.Null(await _keeper.ChangeAsync(Mia, asked, _ => [Made()]));
        Assert.Empty(await _keeper.WorldAsync(Mia));
        Assert.NotNull(await _keeper.ChangeAsync(Leo, asked, _ => [Made()]));
        Assert.NotNull(await _keeper.ChangeAsync(Mia, _clock.Now, _ => [Made()]));
    }

    // An account is deleted in an instance that is nobody's, while the person's own instance may still be writing
    [Fact]
    public async Task ADeletionInAnotherInstanceHoldsHereToo()
    {
        var elsewhere = new Keeper(_shelf, _reader, _clock);
        var asked = _clock.Now;
        _clock.Now += TimeSpan.FromSeconds(5);
        await elsewhere.ForgetAsync(Mia);
        _clock.Now += TimeSpan.FromSeconds(5);

        Assert.Null(await _keeper.ChangeAsync(Mia, asked, _ => [Made()]));
        Assert.Empty(await _keeper.WorldAsync(Mia));
        Assert.NotNull(await _keeper.ChangeAsync(Mia, _clock.Now, _ => [Made()]));
    }

    [Fact]
    public async Task ALinkThatWasBeingCheckedIsNotMadeAfterItsPersonStoppedSharing()
    {
        var reading = new TaskCompletionSource<bool>();
        var keeper = new Keeper(_shelf, new Slow(reading.Task), _clock);
        var sharing = keeper.ShareAsync(Mia, [Made()]);
        _clock.Now += TimeSpan.FromSeconds(1);
        await _keeper.StopSharingAsync(Mia);
        reading.SetResult(true);

        Assert.Equal(new Shared(null, Keeper.TakenBack), await sharing.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal(0, _shelf.Links);

        _clock.Now += TimeSpan.FromSeconds(1);
        Assert.NotNull((await _keeper.ShareAsync(Mia, [Made()])).Key);
    }

    [Fact]
    public async Task AWorldThatIsBeingWrittenIsDeletedWithTheRest()
    {
        var database = new TaskCompletionSource();
        _shelf.WhileSaving = () => database.Task;
        var saving = _keeper.ChangeAsync(Mia, _clock.Now, _ => [Made()]);
        _clock.Now += TimeSpan.FromSeconds(1);
        var forgetting = _keeper.ForgetAsync(Mia);
        database.SetResult();
        await Task.WhenAll(saving, forgetting).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Empty(await _keeper.WorldAsync(Mia));
    }

    [Fact]
    public async Task ALinkAskedForBeforeADeletionIsNotMadeAfterIt()
    {
        var reading = new TaskCompletionSource<bool>();
        var keeper = new Keeper(_shelf, new Slow(reading.Task), _clock);
        var sharing = keeper.ShareAsync(Mia, [Made()]);
        _clock.Now += TimeSpan.FromSeconds(1);
        await keeper.ForgetAsync(Mia).WaitAsync(TimeSpan.FromSeconds(30));
        reading.SetResult(true);

        Assert.Equal(new Shared(null, Keeper.TakenBack), await sharing.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal(0, _shelf.Links);
    }

    private sealed class Slow(Task<bool> answer) : IChecker
    {
        public Task<bool> IsFineAsync(IReadOnlyList<Cheat> cheats) => answer;
    }

    [Fact]
    public async Task ADayHasItsLimitAndTheNextDayIsNew()
    {
        for (var i = 0; i < Allowance.Most(Use.Write); i++)
        {
            Assert.Null(await _keeper.UseAsync(Mia, Use.Write));
        }

        Assert.True(await _keeper.IsEnoughAsync(Mia, Use.Write));
        Assert.Equal(Allowance.Enough(Use.Write), await _keeper.UseAsync(Mia, Use.Write));
        Assert.Null(await _keeper.UseAsync(Leo, Use.Write));
        Assert.Null(await _keeper.UseAsync(Mia, Use.Talk));

        _clock.Now += TimeSpan.FromDays(1);
        Assert.Null(await _keeper.UseAsync(Mia, Use.Write));
    }

    [Fact]
    public async Task DeletingYourDataDoesNotGiveANewDay()
    {
        for (var i = 0; i < Allowance.Most(Use.Share); i++)
        {
            await _keeper.UseAsync(Mia, Use.Share);
        }

        await _keeper.ForgetAsync(Mia);
        _clock.Now += TimeSpan.FromSeconds(1);

        Assert.Equal(Allowance.Enough(Use.Share), (await _keeper.ShareAsync(Mia, [Made()])).WhyNot);
        Assert.Empty(_reader.Read);
    }

    [Fact]
    public async Task WhatNobodyUsedForNinetyDaysIsDeletedAndAVisitKeepsIt()
    {
        var (visited, left) = (await LinkAsync(Mia, Made()), await LinkAsync(Mia, Made("b")));
        await _keeper.ChangeAsync(Mia, _clock.Now, _ => [Made()]);
        await _keeper.ChangeAsync(Leo, _clock.Now, _ => [Made()]);

        _clock.Now += TimeSpan.FromDays(60);
        await _keeper.VisitAsync(visited);
        await _keeper.WorldAsync(Leo);
        _clock.Now += TimeSpan.FromDays(31);

        Assert.Equal((1, 1), await _keeper.ForgetUnusedAsync());

        // The real store compares these with its own rows, so what it is asked for is the rule
        Assert.Equal((_clock.Now - TimeSpan.FromDays(90), DateOnly.FromDateTime(_clock.Now.UtcDateTime), _clock.Now - TimeSpan.FromDays(1)), _shelf.Taken);
        Assert.NotNull(await _keeper.VisitAsync(visited));
        Assert.Null(await _keeper.VisitAsync(left));
        Assert.Empty(await _keeper.WorldAsync(Mia));
        Assert.Single(await _keeper.WorldAsync(Leo));
    }

    [Fact]
    public void AWorldFromBeforeTheTableGoesWhenNothingWroteItForNinetyDays()
    {
        var since = _clock.Now - Keeper.Lifetime;

        Assert.True(Keeper.IsLeft(since.UtcDateTime.AddSeconds(-1), since));
        Assert.False(Keeper.IsLeft(since.UtcDateTime, since));
        Assert.False(Keeper.IsLeft(null, since));
    }

    [Fact]
    public async Task TheTimeOfADeletionIsKeptForADayOnly()
    {
        await _keeper.ForgetAsync(Mia);
        await _keeper.StopSharingAsync(Leo);
        _clock.Now += TimeSpan.FromHours(23);
        await _keeper.ForgetUnusedAsync();
        Assert.Equal(2, _shelf.Marks);

        _clock.Now += TimeSpan.FromHours(2);
        await _keeper.ForgetUnusedAsync();
        Assert.Equal(0, _shelf.Marks);
    }

    [Theory]
    [InlineData("")]
    [InlineData("../../etc")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF")]
    [InlineData("0123456789abcdef0123456789abcdef'; DROP TABLE cheatcode_link; --")]
    public async Task WhatIsNoKeyNeverReachesTheStore(string key)
    {
        Assert.Null(await _keeper.VisitAsync(key));
        Assert.Empty(_shelf.Tried);
    }
}
