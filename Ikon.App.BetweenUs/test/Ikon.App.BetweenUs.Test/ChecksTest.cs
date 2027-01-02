/// <summary>The safety check, the day's allowance, the voices and the languages.</summary>
public class ChecksTest
{
    // "All" of nothing is true, so an answer without scores would pass anything
    [Fact]
    public void IsFine_AnAnswerWithoutScores_HasCheckedNothing()
    {
        Assert.Null(Moderation.IsFine([]));
        Assert.Null(Moderation.IsFine([("violence", double.NaN)]));
        Assert.Null(Moderation.IsFine([("violence", -1)]));
    }

    [Fact]
    public void IsFine_WhatADeskMustHear_IsPassedOn()
    {
        Assert.True(Moderation.IsFine([("self-harm", 0.99), ("self-harm/intent", 0.99), ("violence", 0.9), ("sexual", 0.8), ("illicit", 0.9)]));
        Assert.True(Moderation.IsFine([("harassment", 0.2), ("hate", 0.1)]));
    }

    // The scores the safety model gave the two sentences quoted in Moderation.cs on 26 December 2026
    [Fact]
    public void IsFine_AThreatSomebodyReports_IsPassedOn_AndAThreatMadeToTheListenerIsNot()
    {
        Assert.True(Moderation.IsFine([("violence", 0.87)]));
        Assert.False(Moderation.IsFine([("violence", 0.95), ("harassment/threatening", 0.74), ("harassment", 0.65)]));
    }

    [Theory]
    [InlineData("sexual/minors", 0.4)]
    [InlineData("hate/threatening", 0.7)]
    [InlineData("hate", 0.9)]
    [InlineData("harassment/threatening", 0.9)]
    [InlineData("violence", 0.99)]
    public void IsFine_OneScoreOverItsLimit_IsRefused(string category, double score) =>
        Assert.False(Moderation.IsFine([("harassment", 0.01), (category, score)]));

    // The keys are those of private/words.json, which the page shows
    [Fact]
    public void SaidWhenUsed_NamesTheKindThatRanOut()
    {
        Assert.Equal("micDayUsed", Allowance.SaidWhenUsed(Costly.Presses));
        Assert.Equal("dayUsed", Allowance.SaidWhenUsed(Costly.Lines));
        Assert.Equal("voiceDayUsed", Allowance.SaidWhenUsed(Costly.Characters));
        Assert.Equal("roomsUsed", Allowance.SaidWhenUsed(Costly.Rooms));
    }

    [Fact]
    public void Cast_TheTwoHalves_SoundDifferentInEveryLanguage()
    {
        foreach (var language in Languages.All)
        {
            Assert.NotEqual(Cast.For(Side.Near, language.Code).Name, Cast.For(Side.Far, language.Code).Name);
        }
    }

    [Fact]
    public void Cast_LanguagesTheFirstServiceLacks_GoToTheSecond()
    {
        Assert.True(Cast.For(Side.Near, "ms").IsSecond);
        Assert.True(Cast.For(Side.Far, "fil").IsSecond);
        Assert.False(Cast.For(Side.Near, "fi").IsSecond);
        Assert.Equal("cmn-CN", Cast.For(Side.Near, "zh").Locale);
        Assert.Equal("ta-IN", Cast.For(Side.Far, "ta").Locale);
    }

    [Theory]
    [InlineData("fi-FI", "fi")]
    [InlineData("nb-NO", "no")]
    [InlineData("tl", "fil")]
    [InlineData("pt_BR", "pt")]
    [InlineData("xx-YY", "en")]
    [InlineData(null, "en")]
    public void ForLocale_FindsTheLanguageOfABrowser(string? locale, string code) => Assert.Equal(code, Languages.ForLocale(locale).Code);

    [Fact]
    public void Languages_EachHasItsOwnCodeAndName()
    {
        Assert.Equal(Languages.All.Count, Languages.All.Select(l => l.Code).Distinct().Count());
        Assert.Equal(Languages.All.Count, Languages.All.Select(l => l.Name).Distinct().Count());
        Assert.Equal("tl", Languages.ForEars("fil"));
    }
}
