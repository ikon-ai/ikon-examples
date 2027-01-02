public class KeepingTests
{
    private static readonly DateTimeOffset Noon = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_ride_that_is_being_written_is_deleted_with_the_rest()
    {
        var keeping = new Keeping();
        var rows = new List<string> { "old ride" };
        var database = new TaskCompletionSource();
        var saving = keeping.SaveAsync("mia", Noon, async () =>
        {
            await database.Task;
            rows.Add("ride");
        });
        var forgetting = keeping.ForgetAsync("mia", Noon.AddSeconds(1), async () => rows.Clear());
        database.SetResult();
        await Task.WhenAll(saving, forgetting);

        Assert.Empty(rows);
    }

    [Fact]
    public async Task What_began_before_a_deletion_is_not_written_after_it_but_new_things_are()
    {
        var keeping = new Keeping();
        var rows = new List<string>();
        await keeping.ForgetAsync("mia", Noon, async () => rows.Clear());

        Assert.False(await keeping.SaveAsync("mia", Noon.AddSeconds(-30), async () => rows.Add("ride from before")));
        Assert.True(await keeping.SaveAsync("leo", Noon.AddSeconds(-30), async () => rows.Add("leo's ride")));
        Assert.True(await keeping.SaveAsync("mia", Noon.AddSeconds(5), async () => rows.Add("new ride")));
        Assert.Equal(["leo's ride", "new ride"], rows);
    }

    [Fact]
    public async Task A_failed_deletion_still_keeps_old_things_out()
    {
        var keeping = new Keeping();
        await Assert.ThrowsAsync<IOException>(() => keeping.ForgetAsync("mia", Noon, () => throw new IOException()));

        Assert.False(await keeping.SaveAsync("mia", Noon, () => throw new InvalidOperationException("It must not be written")));
    }
}

public class NameTests
{
    private static readonly Race Two = RaceRules.Join(RaceRules.Join(Race.Empty, 1, "mia", "Mia"), 2, "leo", "Leo");

    [Fact]
    public void A_name_that_nobody_has_checked_is_a_number()
    {
        Assert.Equal("Rider 3", Words.NameFor("Mia", isChecked: false, color: 2));
        Assert.Equal("Mia", Words.NameFor("Mia", isChecked: true, color: 2));
    }

    [Fact]
    public void Who_is_forgotten_rides_on_as_a_number_and_the_others_keep_their_names()
    {
        Assert.Equal(["Rider 1", "Leo"], RaceRules.Rename(Two, "mia", "").Riders.Select(r => r.Name));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("friends", false)]
    public void A_ride_with_friends_is_not_for_everybody(string? room, bool isForEverybody) => Assert.Equal(isForEverybody, RaceRules.IsForEverybody(room));

    [Fact]
    public void A_threat_or_hate_is_refused_and_an_unreadable_score_too()
    {
        Assert.True(Words.IsForAllAges([("violence", 0.6), ("harassment", 0.5), ("hate", 0.1)]));
        Assert.False(Words.IsForAllAges([("hate/threatening", 0.3)]));
        Assert.False(Words.IsForAllAges([("violence", 0.9)]));
        Assert.False(Words.IsForAllAges([("violence", double.NaN)]));
    }
}

public class AllowanceTests
{
    [Theory]
    [InlineData(Costly.Mountain)]
    [InlineData(Costly.Name)]
    public void The_last_one_of_a_day_is_allowed_and_the_next_is_not(Costly what)
    {
        Assert.Null(Allowance.WhyNot(what, Allowance.Most(what)));
        Assert.NotNull(Allowance.WhyNot(what, Allowance.Most(what) + 1));
    }
}
