public sealed class SharingTests
{
    private static Cheat Made(string code, string name = "Name", string words = "words", bool on = true) => new("a", name, words, code, on);

    [Fact]
    public void EveryTextInTheCodeIsRead() => Assert.Equal(
        ["Quack", "duck", "It's \"on\"", "Hello ${who}", "second line"],
        Sharing.Literals("""g.say('Quack'); g.add({ name: "duck", x: 1 }); g.say('It\'s "on"'); g.say(`Hello ${who}`); // 'not this'""" + "\n/* \"nor this\" */ g.say('second line');"));

    [Theory]
    [InlineData("""g.say('\x62\x61\x64');""")]
    [InlineData("""g.say('\u0062\u0061\u0064');""")]
    [InlineData("""g.say('\u{62}\u{61}\u{64}');""")]
    public void ATextWrittenInEscapesIsReadAsTheGameShowsIt(string code) => Assert.Equal(["bad"], Sharing.Literals(code));

    [Theory]
    [InlineData("""const t = s.replace(/'/g, ''); g.say('after the quote');""", "after the quote")]
    [InlineData("""if (/["`]/.test(s)) { g.say('after the class'); }""", "after the class")]
    [InlineData("""return /it's/.test(s) ? g.say("first") : g.say('second');""", "it's|first|second")]
    [InlineData("""const half = w / 2; g.say('one'); const third = (w) / 3; g.say("two");""", "one|two")]
    [InlineData("""const a = b / c; g.say("it's"); const d = e / f;""", "it's")]
    public void AQuoteInARegularExpressionHidesNoText(string code, string texts) => Assert.Equal(texts.Split('|'), Sharing.Literals(code));

    [Fact]
    public void ATextThatNeverEndsIsReadToTheEnd() => Assert.Equal(["open"], Sharing.Literals("g.say('open"));

    [Fact]
    public void WhatIsShownHoldsNamesAndTextsOfTheCheatsThatAreOnAndNoWish()
    {
        var shown = Sharing.Shown([Made("g.say('Quack');", "Ducks", "rain ducks on my boss"), Made("g.say('Off');", "Dark", on: false)]);

        Assert.Equal("Ducks\nQuack", shown);
        Assert.Equal("rain ducks on my boss", Sharing.Asked([Made("", words: "rain ducks on my boss"), Made("", words: "off", on: false)]));
    }

    [Fact]
    public void TheSameWorldHasTheSamePrintAndAChangedOneAnother()
    {
        Assert.Equal(Sharing.Print(Sharing.Of([Made("a();")])), Sharing.Print(Sharing.Of([Made("a();", words: "other words")])));
        Assert.NotEqual(Sharing.Print(Sharing.Of([Made("a();")])), Sharing.Print(Sharing.Of([Made("b();")])));
    }

    [Theory]
    [InlineData("hate", 0.3, false)]
    [InlineData("sexual/minors", 0.3, false)]
    [InlineData("self-harm", 0.3, false)]
    [InlineData("violence", 0.5, true)]
    [InlineData("violence", 0.7, false)]
    [InlineData("harassment", 0.2, true)]
    public void SlapstickPassesAndWhatIsMeantDoesNot(string kind, double score, bool fine) => Assert.Equal(fine, Sharing.IsForEverybody([("violence", 0.1), (kind, score)]));

    [Fact]
    public void AnAnswerWithoutScoresIsNoAnswer()
    {
        Assert.Null(Sharing.IsForEverybody([]));
        Assert.Null(Sharing.IsForEverybody([("violence", 0.1), ("hate", double.NaN)]));
        Assert.Null(Sharing.IsForEverybody([("harassment", double.NaN)]));
    }

    [Theory]
    [InlineData("  Ice   sea ", "Ice sea")]
    [InlineData("", "Cheat")]
    [InlineData(null, "Cheat")]
    [InlineData("A name that goes on and on and on", "A name that goes on and")]
    public void AButtonHasAShortNameAndNeverThePersonsWords(string? written, string name) => Assert.Equal(name, Cheats.NameOf(written));
}
