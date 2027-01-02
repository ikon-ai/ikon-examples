public class KeepingTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task NothingThatBeganBeforeADeletionIsWrittenAfterIt()
    {
        var keeping = new Keeping();
        Assert.Equal("memo", await keeping.KeepAsync("sam", Noon, () => Task.FromResult<string?>("memo")));
        await keeping.ForgetAsync("sam", Noon.AddMinutes(5), () => Task.CompletedTask);
        Assert.Null(await keeping.KeepAsync("sam", Noon.AddMinutes(4), () => Task.FromResult<string?>("memo")));
        Assert.Null(await keeping.KeepAsync("sam", Noon.AddMinutes(5), () => Task.FromResult<string?>("memo")));
        Assert.Equal("memo", await keeping.KeepAsync("sam", Noon.AddMinutes(6), () => Task.FromResult<string?>("memo")));
        Assert.Equal("memo", await keeping.KeepAsync("kim", Noon, () => Task.FromResult<string?>("memo")));
    }

    [Fact]
    public void TheFloorIsThePersonsUntilEveryPressHasBeenDealtWith()
    {
        var floor = new Floor();
        Assert.False(floor.IsThePersons);
        Assert.Null(floor.Free);
        Assert.True(floor.Give());

        // Two pages of one person each hold the button
        floor.Take();
        floor.Take();
        var free = floor.Free!;
        Assert.True(floor.IsThePersons);
        Assert.False(floor.Give());
        Assert.True(floor.IsThePersons);
        Assert.False(free.IsCompleted);
        Assert.True(floor.Give());
        Assert.False(floor.IsThePersons);
        Assert.True(free.IsCompleted);

        // A press that never ended is given up, and the next one is waited for anew
        floor.Take();
        var stuck = floor.Free!;
        floor.GiveUp();
        Assert.True(stuck.IsCompleted);
        Assert.False(floor.IsThePersons);
        floor.Take();
        Assert.NotSame(stuck, floor.Free);
        Assert.True(floor.Give());
    }

    [Fact]
    public void APressThatWasCutOffSaysSo()
    {
        var press = new Press(rate: 100, channels: 1, TimeSpan.FromSeconds(2));
        press.Add(new float[200]);
        Assert.False(press.IsCutOff);
        press.Add(new float[1]);
        Assert.True(press.IsCutOff);
        Assert.Equal(TimeSpan.FromSeconds(2), press.Length);

        var across = new Press(rate: 100, channels: 1, TimeSpan.FromSeconds(2));
        across.Add(new float[150]);
        across.Add(new float[100]);
        Assert.True(across.IsCutOff);
    }

    [Fact]
    public void WordsBegunForADebateAreNoNewDecisionOnceItIsOver()
    {
        // The button went down while the table argued, and came up when the memo was on the page
        Assert.False(new Moment(4, IsBusy: true).IsStill(new Moment(4, IsBusy: false)));
        Assert.True(new Moment(4, IsBusy: true).IsStill(new Moment(4, IsBusy: true)));

        // With nothing on the table, or its memo, what is said is the next decision
        Assert.True(new Moment(4, IsBusy: false).IsStill(new Moment(4, IsBusy: false)));

        // The table was cleared or given another decision meanwhile
        Assert.False(new Moment(4, IsBusy: false).IsStill(new Moment(5, IsBusy: true)));
        Assert.False(new Moment(4, IsBusy: true).IsStill(new Moment(5, IsBusy: true)));
    }

    [Fact]
    public void APressIsNeverLongerThanTheLongest()
    {
        var press = new Press(rate: 100, channels: 1, TimeSpan.FromSeconds(2));
        press.Add(new float[20]);
        Assert.False(press.IsWorthHearing);
        press.Add(new float[150]);
        Assert.True(press.IsWorthHearing);
        press.Add(new float[500]);
        Assert.Equal(200, press.Sound().Length);
        Assert.Equal(TimeSpan.FromSeconds(2), press.Length);
    }

    [Fact]
    public void TheDayEndsAtTheLimitAndNotBefore()
    {
        foreach (var what in Enum.GetValues<Costly>())
        {
            Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what)));
            Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1));
            Assert.NotEqual(DailyLimit.WhyNot(what, int.MaxValue), DailyLimit.WhyNotCounted(what));
        }
    }

    [Fact]
    public void AnAllowanceComesBackWithTime()
    {
        var allowance = new Allowance(most: 2, TimeSpan.FromSeconds(10));
        Assert.True(allowance.Take("sam", Noon));
        Assert.True(allowance.Take("sam", Noon.AddSeconds(1)));
        Assert.False(allowance.Take("sam", Noon.AddSeconds(2)));
        Assert.True(allowance.Take("kim", Noon.AddSeconds(2)));
        Assert.True(allowance.Take("sam", Noon.AddSeconds(10)));
    }

    [Fact]
    public void OnlyWhatCanBeAnIdIsLookedUp()
    {
        Assert.True(Stored.MayBeId("abc123defg"));
        Assert.False(Stored.MayBeId(""));
        Assert.False(Stored.MayBeId(null));
        Assert.False(Stored.MayBeId(new string('a', 41)));
        Assert.False(Stored.MayBeId("abc'; drop"));
        Assert.NotEqual(Stored.Short("abc123defg"), "abc123defg"[..8]);
    }
}
