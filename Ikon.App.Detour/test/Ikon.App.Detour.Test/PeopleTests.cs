public class KeepingTests
{
    private static readonly DateTimeOffset Noon = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_hunt_that_is_being_shared_is_deleted_with_the_rest()
    {
        var keeping = new Keeping();
        var files = new List<string> { "old hunt" };
        var storage = new TaskCompletionSource();
        var sharing = keeping.SaveAsync("mia", Noon, async () =>
        {
            await storage.Task;
            files.Add("hunt");
        });
        var forgetting = keeping.ForgetAsync("mia", Noon.AddSeconds(1), async () => files.Clear());
        storage.SetResult();
        await Task.WhenAll(sharing, forgetting);

        Assert.Empty(files);
    }

    [Fact]
    public async Task What_began_before_a_deletion_is_not_written_after_it_but_new_things_are()
    {
        var keeping = new Keeping();
        var files = new List<string>();
        await keeping.ForgetAsync("mia", Noon, async () => files.Clear());

        // The room still runs: a name that was being checked, or a hunt that was being shared, comes in late
        Assert.True(keeping.IsForgotten("mia", Noon.AddSeconds(-30)));
        Assert.False(await keeping.SaveAsync("mia", Noon.AddSeconds(-30), async () => files.Add("hunt from before")));
        Assert.True(await keeping.SaveAsync("leo", Noon.AddSeconds(-30), async () => files.Add("leo's hunt")));
        Assert.True(await keeping.SaveAsync("mia", Noon.AddSeconds(5), async () => files.Add("new hunt")));
        Assert.Equal(["leo's hunt", "new hunt"], files);
    }

    [Fact]
    public async Task A_failed_deletion_still_keeps_old_things_out()
    {
        var keeping = new Keeping();
        await Assert.ThrowsAsync<IOException>(() => keeping.ForgetAsync("mia", Noon, () => throw new IOException()));

        Assert.False(await keeping.SaveAsync("mia", Noon, () => throw new InvalidOperationException("It must not be written")));
    }
}

public class PeopleTests
{
    private const int Today = 750_000;
    private static readonly DateTimeOffset Noon = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_name_that_has_not_passed_its_check_is_a_colour()
    {
        Assert.Equal("Coral", Rules.NameFor("Mia", isChecked: false, "Coral"));
        Assert.Equal("Mia", Rules.NameFor("Mia", isChecked: true, "Coral"));
        Assert.Equal("Coral", Rules.NameFor("", isChecked: true, "Coral"));
        Assert.Equal("Coral", Rules.NameFor(null, isChecked: false, "Coral"));
    }

    [Fact]
    public void The_allowance_is_for_one_person_and_one_day()
    {
        var used = new Allowance(Day: 10);

        for (var i = 0; i < Allowance.Most(Costly.Hunt); i++)
        {
            Assert.Null(used.WhyNot(Costly.Hunt));
            used = used.Use(Costly.Hunt);
        }

        Assert.NotNull(used.WhyNot(Costly.Hunt));
        Assert.Null(used.WhyNot(Costly.Question));
        Assert.NotNull(used.On(10).WhyNot(Costly.Hunt));
        Assert.Null(used.On(11).WhyNot(Costly.Hunt));
    }

    [Fact]
    public void A_hunt_that_nobody_has_ridden_for_90_days_leaves_the_rooms_list()
    {
        ImmutableList<Ridden> hunts =
        [
            new(FirstHunt.Hunt with { Id = "new" }, 100, Today - 1),
            new(FirstHunt.Hunt with { Id = "edge" }, 100, Today - Rules.KeptDays),
            new(FirstHunt.Hunt with { Id = "old" }, 100, Today - Rules.KeptDays - 1),
            new(FirstHunt.Hunt with { Id = "undated" }, 100),
        ];

        var fresh = Rules.Fresh(hunts, Today);
        Assert.Equal(["new", "edge", "undated"], fresh.Select(h => h.Hunt.Id));

        // One from before days were written down gets today's, so that it can grow old from now on
        Assert.Equal(Today, fresh[2].RiddenOn);
        Assert.Same(fresh, Rules.Fresh(fresh, Today));
        Assert.Equal(Today + 5, Rules.Remember(fresh, new Run(fresh[0].Hunt, 1) { Seconds = 50 }, Today + 5)[0].RiddenOn);
    }

    [Fact]
    public void A_shared_hunt_that_nobody_has_opened_for_90_days_is_old()
    {
        (string, DateTimeOffset)[] files = [("hunts/a/1.json", Noon.AddDays(-91)), ("hunts/a/2.json", Noon.AddDays(-89)), ("hunts/b/3.json", Noon.AddDays(-400))];

        Assert.Equal(["hunts/a/1.json", "hunts/b/3.json"], Rules.Old(files, Noon));
    }

    [Fact]
    public void Everything_an_AI_wrote_in_a_hunt_is_checked_and_a_hunt_from_before_the_check_says_so()
    {
        var hunt = FirstHunt.Hunt;
        Assert.Contains(hunt.Title, hunt.Words, StringComparison.Ordinal);
        Assert.All(hunt.Clues, c => Assert.Contains(c.Riddle, hunt.Words, StringComparison.Ordinal));
        Assert.All(hunt.Clues, c => Assert.Contains(c.Hint, hunt.Words, StringComparison.Ordinal));

        var kept = JsonSerializer.Deserialize<Ridden>("""{"Hunt":{"Id":"h","Title":"T","Start":{"X":1,"Y":2},"Heading":0,"Clues":[]},"Best":90}""")!;
        Assert.False(kept.Hunt.IsChecked);
        Assert.Equal(0, kept.RiddenOn);
        Assert.False(Rules.Arrange(new City([], []), "h", "T", new Spot(0, 0), 0, [])?.IsChecked ?? false);
    }

    [Theory]
    [InlineData("sexual", 0.4, false)]
    [InlineData("hate", 0.3, true)]
    [InlineData("violence", 0.5, true)] // a ghost story
    [InlineData("violence", 0.7, false)]
    [InlineData("violence/graphic", 0.5, false)]
    public void A_ghost_may_be_spooky_and_nothing_else_slips_through(string kind, double score, bool isFit) =>
        Assert.Equal(isFit, Rules.IsForAllAges([("harassment", 0.01), (kind, score)]));
}
