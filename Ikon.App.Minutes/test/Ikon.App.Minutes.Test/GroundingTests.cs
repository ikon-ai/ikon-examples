public class GroundingTests
{
    private static readonly Grounding.Ground Said = new(["We meet Martha in Helsinki on Mondays at 9:30", "It costs 1,200 euros"]);

    [Theory]
    [InlineData("It costs 1200 euros")]
    [InlineData("It costs 1.200 euros")]
    [InlineData("We meet at 9:30")]
    [InlineData("See you on Monday")]
    [InlineData("Nähdään Helsingissä")]
    [InlineData("1. Meet Martha\n2. Pay with VAT")]
    [InlineData("Dear Martha,\nThank you")]
    public void WhatWasSaidStays(string text) => Assert.Equal(text, Grounding.Check(text, Said, []));

    [Theory]
    [InlineData("It costs 1300 euros", "It costs [Which number?] euros")]
    [InlineData("It costs 12000 euros", "It costs [Which number?] euros")]
    [InlineData("We meet Martin there", "We meet [Which name?] there")]
    [InlineData("We meet at 9:45", "We meet at [Which number?]")]
    [InlineData("See you on Friday", "See you on [Which name?]")]
    public void WhatNobodySaidBecomesAQuestion(string text, string expected) => Assert.Equal(expected, Grounding.Check(text, Said, []));

    /// <summary>A wrong amount is the worst mistake of the app, so "1.50" must never pass as 150.</summary>
    [Theory]
    [InlineData("it went up by 1.5 percent", "1.5", true)]
    [InlineData("it went up by 1.5 percent", "1,5", true)]
    [InlineData("it went up by 1.5 percent", "1.50", true)]
    [InlineData("it went up by 1.5 percent", "15", false)]
    [InlineData("it went up by 1.5 percent", "5", false)]
    [InlineData("that is 1.50 each", "150", false)]
    [InlineData("we pay 1200 for it", "12.00", false)]
    [InlineData("we pay 1200 for it", "1,200.00", true)]
    [InlineData("we pay 12 for it", "12.00", true)]
    [InlineData("we start at 10:00", "10", true)]
    [InlineData("we start at 9:30", "30", true)]
    public void ANumberCountsByItsValue(string said, string written, bool isSaid) =>
        Assert.Equal(isSaid, new Grounding.Ground([said]).HasNumber(written));

    [Fact]
    public void ADecimalInATextIsOneNumber() =>
        Assert.Equal("It rose [Which number?] percent, not 1.5", Grounding.Check("It rose 15 percent, not 1.5", new(["it went up by 1.5 percent"]), []));

    [Fact]
    public void AFactCountsOnlyWhenItsWordsWereSaid()
    {
        Assert.Equal("It costs 1 200 €", Grounding.Check("It costs 1 200 €", Said, []));
        Assert.Equal("Wir treffen uns Montag", Grounding.Check("Wir treffen uns Montag", new(["see you on Monday"]), [new Fact { Written = "Montag", Said = "Monday" }]));
        Assert.NotEqual("Wir treffen uns Dienstag", Grounding.Check("Wir treffen uns Dienstag", new(["see you on Monday"]), [new Fact { Written = "Dienstag", Said = "Tuesday" }]));
    }

    [Fact]
    public void AQuestionInBracketsIsLeftAlone() =>
        Assert.Equal("We come on [Which day in May?].", Grounding.Check("We come on [Which day in May?].", Said, []));

    [Theory]
    [InlineData("let's take the green one then", true)]
    [InlineData("let's take the red one then", true)]
    [InlineData("what about the price of it", false)]
    [InlineData("yes", false)]
    public void TheSameWordsAtTheSameTimeAreAnEcho(string text, bool isEcho)
    {
        Line[] lines = [new(1, "anna", "Anna", "Let's take the green one, then", 10, 12)];

        Assert.Equal(isEcho, Echo.IsOf(lines, "ben", text, 10.3, 12.2));
        Assert.False(Echo.IsOf(lines, "ben", text, 40, 42));
        Assert.False(Echo.IsOf(lines, "anna", text, 10.3, 12.2));
    }

    [Fact]
    public void TheVoiceOfTheAiIsAnEchoForAsLongAsItSpeaks()
    {
        Line[] lines = [new(1, "", "Minutes", "Two things are open: the day and the price", 10, 10)];

        Assert.True(Echo.IsOf(lines, "ben", "two things are open the day and the price", 13, 17));
    }

    [Theory]
    [InlineData("six boxes at eighty a day", new[] { 6, 80 })]
    [InlineData("a hundred and forty or two hundred and twenty five", new[] { 140, 225 })]
    [InlineData("one thousand two hundred, that is all", new[] { 1200 })]
    [InlineData("twenty and thirty, or ten five", new[] { 20, 30, 10, 5 })]
    [InlineData("on the twenty third, not the twelfth", new[] { 23, 12 })]
    [InlineData("salt and pepper", new int[0])]
    public void SpelledOutNumbersCount(string said, int[] expected) => Assert.Equal(expected, SpokenNumbers.In(Grounding.Plain(said)));

    [Fact]
    public void ADigitIsTheWordThatWasSaid() =>
        Assert.Equal("6 boxes, not [Which number?]", Grounding.Check("6 boxes, not 7", new(["it takes six boxes"]), []));
}
