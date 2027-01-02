public class SmallTests
{
    [Fact]
    public void TheCsvHasARowForEachPersonAndIsTheSameOnEveryMachine()
    {
        var model = new Model(Some.Team(2, days: 3), []);
        var lines = Export.Csv(model, Some.Rows(model, "EN-", "-LL")).Split("\r\n");
        Assert.Equal("Name,2027-01-04,2027-01-05,2027-01-06,Shifts,Paid hours,Nights,Weekend shifts", lines[0]);
        Assert.Equal("A,early,night,,2,15,1,0", lines[1]);
        Assert.Equal("B,,late,late,2,15,0,0", lines[2]);
    }

    [Theory]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("+358", "'+358")]
    [InlineData("-1", "'-1")]
    [InlineData("@x", "'@x")]
    [InlineData("Dunn, Marcus", "\"Dunn, Marcus\"")]
    [InlineData("Ann \"Annie\" Lee", "\"Ann \"\"Annie\"\" Lee\"")]
    [InlineData("Ann Lee", "Ann Lee")]
    public void ANameThatASpreadsheetWouldRunOrSplitIsMadeSafe(string name, string cell) => Assert.Equal(cell, Export.Cell(name));

    [Fact]
    public void ARecordingThatRanItsFullLengthIsHeardCutAtTheLongest()
    {
        var second = Clip.Rate * 2;
        Assert.NotNull(Clip.WhyNot(second / 10));
        Assert.Null(Clip.WhyNot(second * 3));
        Assert.Null(Clip.WhyNot(second * (int)Clip.Longest.TotalSeconds));
        Assert.NotNull(Clip.WhyNot(second * ((int)Clip.Longest.TotalSeconds + 2)));
        // What a page sends when somebody talks until it stops by itself: the block of 2,048 samples at 48 kHz that reaches twelve seconds ends at 192,512 samples
        var full = new byte[192_512 * 2];
        Assert.True(Convert.ToBase64String(full).Length <= Clip.MostCharacters);
        Assert.Null(Clip.WhyNot(full.Length));
        Assert.Equal(192_000 * 2, Clip.Cut(full).Length);
        Assert.Equal(second * 3, Clip.Cut(new byte[second * 3]).Length);
        Assert.Equal([0.5f, -1f], Clip.Samples([0x00, 0x40, 0x00, 0x80]));
    }

    [Theory]
    [InlineData(Costly.Wish)]
    [InlineData(Costly.Talk)]
    [InlineData(Costly.Check)]
    public void TheLastOneOfTheDayIsGivenAndTheNextIsNot(Costly what)
    {
        Assert.Null(DailyLimit.WhyNot(what, DailyLimit.Most(what), 1));
        Assert.NotNull(DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1, null));
    }

    [Theory]
    [InlineData(Costly.Wish)]
    [InlineData(Costly.Talk)]
    [InlineData(Costly.Check)]
    public void EverybodyTogetherHasADayToo(Costly what)
    {
        Assert.Null(DailyLimit.WhyNot(what, 1, DailyLimit.MostForAll(what)));
        var refusal = DailyLimit.WhyNot(what, 1, DailyLimit.MostForAll(what) + 1);
        Assert.NotNull(refusal);
        // Somebody whose own day is used up is told that, not that everybody's is
        Assert.NotEqual(refusal, DailyLimit.WhyNot(what, DailyLimit.Most(what) + 1, null));
        // A count that was not taken for everybody is no yes
        Assert.NotNull(DailyLimit.WhyNot(what, 1, null));
    }

    [Fact]
    public void WordsNobodyScoredAreNotChecked()
    {
        Assert.Equal(Fit.NotChecked, Friendly.Judge([]));
        Assert.Equal(Fit.NotChecked, Friendly.Judge([("hate", double.NaN)]));
        Assert.Equal(Fit.No, Friendly.Judge([("hate", 0.9), ("violence", 0.01)]));
        Assert.Equal(Fit.Yes, Friendly.Judge([("hate", 0.01), ("violence", 0.01)]));
    }

    [Fact]
    public async Task NothingThatBeganBeforeADeletionIsWrittenAfterIt()
    {
        var keeping = new Keeping();
        var at = new DateTimeOffset(2027, 1, 4, 12, 0, 0, TimeSpan.Zero);
        await keeping.ForgetAsync("kim", at, () => Task.CompletedTask);
        Assert.Null(await keeping.KeepAsync("kim", at.AddMinutes(-1), () => Task.FromResult<string?>("written")));
        Assert.Equal("written", await keeping.KeepAsync("kim", at.AddMinutes(1), () => Task.FromResult<string?>("written")));
        Assert.Equal("written", await keeping.KeepAsync("sam", at.AddMinutes(-1), () => Task.FromResult<string?>("written")));
        Assert.Contains(keeping.Forgotten, f => f.Key == "kim" && f.Value == at);
    }

    [Fact]
    public async Task ADeletionThatFailedIsNotRememberedAsDone()
    {
        var keeping = new Keeping();
        var at = new DateTimeOffset(2027, 1, 4, 12, 0, 0, TimeSpan.Zero);
        await Assert.ThrowsAsync<InvalidOperationException>(() => keeping.ForgetAsync("kim", at, () => throw new InvalidOperationException()));
        Assert.Empty(keeping.Forgotten);
        Assert.Equal("written", await keeping.KeepAsync("kim", at.AddMinutes(-1), () => Task.FromResult<string?>("written")));
        // An earlier deletion that worked still stands after a later one failed
        await keeping.ForgetAsync("kim", at, () => Task.CompletedTask);
        await Assert.ThrowsAsync<InvalidOperationException>(() => keeping.ForgetAsync("kim", at.AddHours(1), () => throw new InvalidOperationException()));
        Assert.Contains(keeping.Forgotten, f => f.Key == "kim" && f.Value == at);
    }

    [Fact]
    public void AnOlderViewIsNotSentAfterANewerOne()
    {
        var newest = new Newest();
        var (first, second) = (newest.Next(), newest.Next());
        var sent = new List<long>();
        Assert.True(newest.Send(1, second, () => sent.Add(second)));
        Assert.False(newest.Send(1, first, () => sent.Add(first)));
        // Another page has its own order, and a page that left starts over
        Assert.True(newest.Send(2, first, () => sent.Add(first)));
        newest.Leave(1);
        Assert.True(newest.Send(1, first, () => sent.Add(first)));
        Assert.Equal([second, first, first], sent);
    }

    [Fact]
    public void AnAllowanceComesBackWhenItsStretchHasPassed()
    {
        var allowance = new Allowance(2, TimeSpan.FromMinutes(1));
        var now = new DateTimeOffset(2027, 1, 4, 12, 0, 0, TimeSpan.Zero);
        Assert.True(allowance.Take("kim", now));
        Assert.True(allowance.Take("kim", now.AddSeconds(10)));
        Assert.False(allowance.Take("kim", now.AddSeconds(20)));
        Assert.True(allowance.Take("sam", now.AddSeconds(20)));
        Assert.True(allowance.Take("kim", now.AddSeconds(61)));
    }

    [Fact]
    public void TheLogGetsOnlyTheFirstFourLettersOfATeamsId()
    {
        var id = Stored.NewId();
        Assert.True(Stored.MayBeId(id));
        Assert.False(Stored.MayBeId("../etc/passwd"));
        Assert.False(Stored.MayBeId(id + "x"));
        Assert.Equal(4, Stored.Short(id).Length);
        Assert.DoesNotContain("kim", Stored.Mark("kim"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheExamplesWeeksBeginOnAMonday()
    {
        Assert.Equal(new DateOnly(2027, 1, 4), Sample.MondayFrom(new DateOnly(2027, 1, 4)));
        Assert.Equal(new DateOnly(2027, 1, 4), Sample.MondayFrom(new DateOnly(2026, 12, 29)));
        Assert.Equal(new DateOnly(2027, 1, 4), Sample.MondayFrom(new DateOnly(2027, 1, 3)));
        // Every wish of the example fits its team, whatever Monday it starts on
        var team = Sample.Ward(new DateOnly(2027, 3, 1));
        Assert.All(Sample.AsAsked(team), a => Assert.Null(a.Wish.WhyNot(team)));
        Assert.All(Sample.AsAsked(team), a => Assert.Equal(a.Wish, a.Wish.Tidy()));
    }
}
