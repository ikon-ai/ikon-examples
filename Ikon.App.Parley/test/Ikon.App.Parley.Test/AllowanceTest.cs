/// <summary>The day's count: everything that costs is refused once the day is used, and nothing is counted for what was refused.</summary>
public class AllowanceTest
{
    [Theory]
    [InlineData(Costly.Seconds, 10)]
    [InlineData(Costly.Lines, 5)]
    [InlineData(Costly.Characters, 100)]
    [InlineData(Costly.GuestLines, 1)]
    [InlineData(Costly.Names, 1)]
    [InlineData(Costly.Tables, 1)]
    public void After_UpToTheLimitAndNotPast(Costly what, int amount)
    {
        var most = Allowance.Most(what);

        Assert.Equal(most, Allowance.After(what, most - amount, amount));
        Assert.Null(Allowance.After(what, most - amount + 1, amount));
        Assert.Null(Allowance.After(what, most, amount));
        Assert.Equal(amount, Allowance.After(what, 0, amount));
    }

    [Fact]
    public void After_WhatCanNotBeCounted_IsRefused()
    {
        Assert.Null(Allowance.After(Costly.Characters, 0, -1));
        Assert.Null(Allowance.After(Costly.Characters, 1, int.MaxValue));
    }

    [Fact]
    public void LinesFor_CountsOnceForEachLanguage_AndOnceWhenThereIsNone()
    {
        Assert.Equal(1, Allowance.LinesFor(0));
        Assert.Equal(5, Allowance.LinesFor(5));
    }

    // The keys are those of private/words.json, which the page shows
    [Fact]
    public void SaidWhenUsed_NamesTheKindThatRanOut()
    {
        Assert.Equal("namesUsed", Allowance.SaidWhenUsed(Costly.Names));
        Assert.Equal("dayUsed", Allowance.SaidWhenUsed(Costly.Lines));
        Assert.Equal("micDayUsed", Allowance.SaidWhenUsed(Costly.Seconds));
        Assert.Equal("voiceDayUsed", Allowance.SaidWhenUsed(Costly.Characters));
        Assert.Equal("tables", Allowance.SaidWhenUsed(Costly.Tables));
    }
}
