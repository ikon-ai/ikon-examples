public class KeeperTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private readonly Memory _memory = new();
    private readonly Clock _clock = new(Noon);
    private readonly Keeper _keeper;

    public KeeperTests() => _keeper = new Keeper(_memory, _clock);

    [Theory]
    [InlineData(Costly.Name)]
    [InlineData(Costly.Show)]
    public async Task ADayHasSoManyAndTheNextOneIsRefusedByName(Costly what)
    {
        for (var i = 0; i < Allowance.Most(what); i++)
        {
            Assert.Null(await _keeper.WhyNotAsync("ann", what));
        }

        var why = await _keeper.WhyNotAsync("ann", what);

        Assert.NotNull(why);
        // The message says which of the two has run out
        Assert.NotEqual(why, Allowance.WhyNot(what == Costly.Name ? Costly.Show : Costly.Name, int.MaxValue));
        Assert.Null(await _keeper.WhyNotAsync("bob", what));
    }

    [Fact]
    public async Task ANewDayBeginsAtMidnightUtc()
    {
        for (var i = 0; i <= Allowance.Most(Costly.Name); i++)
        {
            await _keeper.WhyNotAsync("ann", Costly.Name);
        }

        _clock.Now = Noon.AddHours(11.9);
        Assert.NotNull(await _keeper.WhyNotAsync("ann", Costly.Name));

        _clock.Now = Noon.AddHours(12.1);
        Assert.Null(await _keeper.WhyNotAsync("ann", Costly.Name));
    }

    [Fact]
    public async Task DeletingDoesNotGiveANewDay()
    {
        for (var i = 0; i < Allowance.Most(Costly.Name); i++)
        {
            await _keeper.WhyNotAsync("ann", Costly.Name);
        }

        await _keeper.ForgetAsync("ann");

        Assert.NotNull(await _keeper.WhyNotAsync("ann", Costly.Name));
    }

    [Fact]
    public async Task ANameThatWasBeingCheckedWhenItsPersonDeletedTheirDataIsFound()
    {
        var begun = new Dictionary<string, DateTimeOffset> { ["early"] = Noon.AddSeconds(-5), ["late"] = Noon.AddSeconds(5), ["never"] = Noon.AddSeconds(-5) };
        await _keeper.ForgetAsync("early");
        await _keeper.ForgetAsync("late");

        // "early" sent a name and then deleted, "late" deleted and then came back with a name
        Assert.Equal(["early"], await _keeper.ForgottenSinceAsync(begun));
    }

    [Fact]
    public async Task TheNightDeletesTheDaysThatAreOverAndOldMarks()
    {
        await _keeper.WhyNotAsync("ann", Costly.Name);
        await _keeper.ForgetAsync("ann");
        _clock.Now = Noon.AddHours(13);
        await _keeper.WhyNotAsync("bob", Costly.Show);
        await _keeper.ForgetAsync("bob");

        _clock.Now = Noon.AddHours(24.5);
        var rows = await _keeper.CleanAsync();

        Assert.Equal(2, rows);
        Assert.Equal([("bob", Costly.Show)], _memory.Used.Keys.Select(k => (k.UserId, k.What)));
        Assert.Equal(["bob"], _memory.Forgotten.Keys);
    }

    [Fact]
    public async Task SomebodyWhoseOwnNamesAreUsedUpDoesNotUseUpTheRooms()
    {
        var room = new RoomNames();

        for (var i = 0; i < Allowance.Most(Costly.Name) + 50; i++)
        {
            await _keeper.WhyNoNameAsync("ann", room);
        }

        // Ann got her five, and her 50 refused tries took nothing from the room
        for (var i = Allowance.Most(Costly.Name); i < Allowance.NamesInRoom; i++)
        {
            Assert.Null(await _keeper.WhyNoNameAsync($"p{i}", room));
        }

        Assert.Equal(Allowance.RoomSpent, await _keeper.WhyNoNameAsync("zoe", room));
        // A name that the room refuses is not counted for its person
        Assert.DoesNotContain(_memory.Used.Keys, k => k.UserId == "zoe");

        _clock.Now = Noon.AddDays(1);
        Assert.Null(await _keeper.WhyNoNameAsync("zoe", room));
    }

    [Fact]
    public async Task ACountThatDoesNotAnswerIsGivenUp()
    {
        // The clock's patience ends at once, and this store never answers
        var keeper = new Keeper(new Silent(), new Clock(Noon) { IsImpatient = true });

        await Assert.ThrowsAsync<TimeoutException>(() => keeper.WhyNotAsync("ann", Costly.Show));
        await Assert.ThrowsAsync<TimeoutException>(() => keeper.WhyNoNameAsync("ann", new RoomNames()));
    }

    private sealed class Silent : IStore
    {
        private static readonly Task<int> Never = new TaskCompletionSource<int>().Task;

        public Task<int> CountAsync(string userId, DateOnly day, Costly what) => Never;

        public Task MarkForgottenAsync(string userId, DateTimeOffset at) => Never;

        public Task<IReadOnlyDictionary<string, DateTimeOffset>> ForgottenAtAsync(IReadOnlyCollection<string> userIds) => throw new NotSupportedException();

        public Task<int> TakeOldAsync(DateOnly today, DateTimeOffset marksSince) => Never;
    }
}
