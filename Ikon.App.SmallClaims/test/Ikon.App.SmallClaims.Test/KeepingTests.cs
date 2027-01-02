public class KeepingTests
{
    [Fact]
    public async Task Nothing_from_before_a_deletion_is_written_after_it()
    {
        var keeping = new Keeping();
        var written = new List<string>();

        async Task<string?> Write(string what)
        {
            written.Add(what);
            return what;
        }

        Assert.Equal("first", await keeping.KeepAsync("ann", Stands.Noon, () => Write("first")));

        await keeping.ForgetAsync("ann", Stands.Noon.AddMinutes(5), async () => written.Clear());

        Assert.Null(await keeping.KeepAsync("ann", Stands.Noon.AddMinutes(4), () => Write("a trial that began before")));
        Assert.Equal("after", await keeping.KeepAsync("ann", Stands.Noon.AddMinutes(6), () => Write("after")));
        Assert.Equal("sam's", await keeping.KeepAsync("sam", Stands.Noon, () => Write("sam's")));
        Assert.Equal(["after", "sam's"], written);

        // What was being read for a page while they deleted is not shown to them again
        Assert.True(keeping.IsForgottenSince("ann", Stands.Noon.AddMinutes(4)));
        Assert.False(keeping.IsForgottenSince("ann", Stands.Noon.AddMinutes(6)));
        Assert.False(keeping.IsForgottenSince("sam", Stands.Noon));

        // An earlier deletion that is heard late does not let older things back in
        await keeping.ForgetAsync("ann", Stands.Noon, async () => { });
        Assert.Null(await keeping.KeepAsync("ann", Stands.Noon.AddMinutes(4), () => Write("late")));
    }

    [Fact]
    public async Task What_two_people_share_is_not_written_once_either_has_deleted_their_data()
    {
        var keeping = new Keeping();
        Assert.Equal("kept", await keeping.KeepForBothAsync("ann", "sam", Stands.Noon, async () => "kept"));
        Assert.Equal("kept", await keeping.KeepForBothAsync("ann", "ann", Stands.Noon, async () => "kept"));

        await keeping.ForgetAsync("sam", Stands.Noon.AddMinutes(5), async () => { });
        Assert.Null(await keeping.KeepForBothAsync("ann", "sam", Stands.Noon, async () => "kept"));
        Assert.Null(await keeping.KeepForBothAsync("sam", "ann", Stands.Noon, async () => "kept"));
        Assert.Equal("kept", await keeping.KeepForBothAsync("ann", "", Stands.Noon, async () => "kept"));
        Assert.Equal("kept", await keeping.KeepForBothAsync("sam", "ann", Stands.Noon.AddMinutes(6), async () => "kept"));

        // The writing itself may find that one of them deleted their data in another room, and then nothing was written
        Assert.Null(await keeping.KeepForBothAsync<string>("ann", "kim", Stands.Noon, async () => null));

        // Two trials of the same two people, brought from either side, both get written
        var both = await Task.WhenAll(Enumerable.Range(0, 40).Select(i => keeping.KeepForBothAsync(i % 2 == 0 ? "kim" : "lee", i % 2 == 0 ? "lee" : "kim", Stands.Noon, async () =>
        {
            await Task.Yield();
            return "kept";
        }))).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.All(both, kept => Assert.Equal("kept", kept));
    }

    [Fact]
    public void The_record_between_two_friends_counts_only_their_own_trials()
    {
        Kept[] trials = [new("ann", "sam"), new("sam", "ann"), new("ann", "sam"), new("ann", "kim"), new("", "sam"), new("ann", "")];

        Assert.Equal((2, 1), Ledger.Between(trials, "ann", "sam"));
        Assert.Equal((1, 2), Ledger.Between(trials, "sam", "ann"));
        Assert.Equal((0, 0), Ledger.Between(trials, "sam", "kim"));
        Assert.Equal((0, 0), Ledger.Between(trials, "sam", ""));
        Assert.Equal((0, 0), Ledger.Between(trials, "ann", "ann"));
    }

    [Fact]
    public void A_day_has_room_for_an_evening_and_no_more()
    {
        foreach (var what in Enum.GetValues<Costly>())
        {
            Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what)));
            Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1));
            Assert.Equal(new Allowance(null, false), DailyLimit.Of(what, DailyLimit.Most(what)));
            Assert.True(DailyLimit.Of(what, DailyLimit.Most(what) + 1) is { WhyNot: not null, IsUsedUp: true });

            // A count that could not be saved refuses this one and uses nothing up, so the microphone stays on the page
            Assert.True(DailyLimit.Of(what, null) is { WhyNot: not null, IsUsedUp: false });
            Assert.InRange(DailyLimit.Most(what), 10, 200);

            // A page that opens after the last one was used offers no more
            Assert.False(DailyLimit.IsUsedUp(what, DailyLimit.Most(what) - 1));
            Assert.True(DailyLimit.IsUsedUp(what, DailyLimit.Most(what)));
        }
    }
}
