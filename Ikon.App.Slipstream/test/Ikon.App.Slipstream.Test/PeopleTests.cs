public class KeepingTests
{
    private static readonly DateTimeOffset Noon = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ALapThatIsBeingWrittenIsDeletedWithTheRest()
    {
        var keeping = new Keeping();
        var rows = new List<string> { "old lap" };
        var database = new TaskCompletionSource();
        var saving = keeping.SaveAsync("mia", Noon, async () =>
        {
            await database.Task;
            rows.Add("lap");
        });
        var forgetting = keeping.ForgetAsync("mia", Noon.AddSeconds(1), async () => rows.Clear());
        database.SetResult();
        await Task.WhenAll(saving, forgetting);

        Assert.Empty(rows);
    }

    [Fact]
    public async Task WhatBeganBeforeADeletionIsNotWrittenAfterItButNewThingsAre()
    {
        var keeping = new Keeping();
        var rows = new List<string>();
        await keeping.ForgetAsync("mia", Noon, async () => rows.Clear());

        Assert.False(await keeping.SaveAsync("mia", Noon.AddSeconds(-30), async () => rows.Add("race from before")));
        Assert.True(await keeping.SaveAsync("leo", Noon.AddSeconds(-30), async () => rows.Add("leo's race")));
        Assert.True(await keeping.SaveAsync("mia", Noon.AddSeconds(5), async () => rows.Add("new race")));
        Assert.Equal(["leo's race", "new race"], rows);
    }

    [Fact]
    public async Task AFailedDeletionStillKeepsOldThingsOut()
    {
        var keeping = new Keeping();
        await Assert.ThrowsAsync<IOException>(() => keeping.ForgetAsync("mia", Noon, () => throw new IOException()));

        Assert.False(await keeping.SaveAsync("mia", Noon, () => throw new InvalidOperationException("It must not be written")));
    }
}

public class NameTests
{
    [Fact]
    public void ANameThatNobodyHasCheckedIsANumber()
    {
        Assert.Equal("Number 8", Words.NameFor("Mia", isChecked: false, seat: 7));
        Assert.Equal("Mia", Words.NameFor("Mia", isChecked: true, seat: 7));
        Assert.Equal("Number 1", Words.NameFor("", isChecked: true, seat: 0));
    }

    [Fact]
    public void WhoIsForgottenLosesTheirNameInTheCarTheResultsAndTheSeason()
    {
        var heat = HeatRules.Join(HeatRules.Join(HeatRules.New(), 1, "mia", "Mia", Driver.Screen), 2, "leo", "Leo", Driver.Wheel);
        heat = HeatRules.Finish(heat, [.. Enumerable.Range(0, HeatRules.Cars).Select(i => new CarNow(3, 90 + i, 40, 0, false, 0, 0, 0, 0, 0, 0))], new double[HeatRules.Cars]);
        var race = Guid.NewGuid();
        var season = new Season([.. heat.Results.Where(r => r.IsPerson).Select(r => new PastResult(race, default, "t", r.UserId, r.Name, r.Seat, r.Place, r.Points, new Dictionary<int, int>()))]);

        var after = HeatRules.Rename(heat, "mia", "");

        Assert.Equal(["Leo", "Number 8"], after.People.Select(s => s.Name));
        Assert.Equal(["Leo", "Number 8"], after.Results.Where(r => r.IsPerson).Select(r => r.Name));
        Assert.Equal(["Leo"], season.Without("mia").Table.Select(s => s.Name));
        Assert.Equal(["Leo", "Number 8"], season.Rename("mia", "").Table.Select(s => s.Name));
    }

    [Fact]
    public void RacingTalkPassesButHateDoesNot()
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
    [InlineData(Costly.Track)]
    [InlineData(Costly.Voice)]
    [InlineData(Costly.Name)]
    public void TheLastOneOfADayIsAllowedAndTheNextIsNot(Costly what)
    {
        Assert.Null(Allowance.WhyNot(what, Allowance.Most(what)));
        Assert.NotNull(Allowance.WhyNot(what, Allowance.Most(what) + 1));
    }
}
