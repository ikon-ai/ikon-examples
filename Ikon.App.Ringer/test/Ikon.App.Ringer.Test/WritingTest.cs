public class WritingTest
{
    private static Player Person(string id, params string[] lines) => new(id, id, 0, []) { Samples = [.. lines.Select(l => new Sample(Kind.Write, "", Answer.Of(l)))] };

    [Theory]
    [InlineData("I don't know, really!", "i dont know, really")]
    [InlineData("Fine — I guess 😀.", "fine, i guess")]
    public void ADraftIsPutInTheHabitsOfSomebodyWhoWritesSmall(string draft, string worn) =>
        Assert.Equal(worn, Habits.Of(["hi all", "i dont mind", "no idea, sorry", "it wont work"]).Wear(draft));

    [Fact]
    public void ADraftGetsTheCapitalAndTheFullStopOfACarefulWriter() =>
        Assert.Equal("A quiet evening.", Habits.Of(["Good evening.", "I had soup.", "It was nice."]).Wear("a quiet evening"));

    [Fact]
    public void AHabitThatComesAndGoesIsLeftToTheDraft()
    {
        var habits = Habits.Of(["Yes.", "no", "Maybe.", "sure"]);
        Assert.Equal("Fine.", habits.Wear("Fine."));
        Assert.Equal("fine", habits.Wear("fine"));
    }

    [Fact]
    public void TheDraftNearestToAWriterHasTheirLengthAndMarks()
    {
        var habits = Habits.Of(["ok", "no way", "ha sure"]);
        Assert.True(habits.GapTo("yes ok") < habits.GapTo("Well, I would think about it for a long while, my friend!"));
    }

    [Theory]
    [InlineData("no emoji ( : )", 0)]
    [InlineData("👩‍👩‍👧 one family", 1)]
    [InlineData("❤️ and 😀", 1)]
    public void EmojiAreCountedInLines(string line, int times) => Assert.Equal(times, Habits.Of([line]).Emoji.Times);

    [Fact]
    public void AJoinedEmojiIsOneEmoji() => Assert.Equal(["👩‍👩‍👧"], Habits.Of(["👩‍👩‍👧"]).Favourites);

    [Fact]
    public void SpeechLooksTheSameWhoeverSaidIt()
    {
        Assert.Equal("The cow left. I don't know why.", Habits.Spoken("The cow left. I don't know why."));
        Assert.Equal("The cow left. I don't know why.", Habits.Spoken("the COW left!!! i dont know why 🐮"));
        Assert.Equal("Well, what's that?", Habits.Spoken("well... whats that?"));
        Assert.Equal("It's a bit bent, its handle too.", Habits.Spoken("its a bit bent, its handle too"));
        Assert.Equal("", Habits.Spoken("🐮"));
    }

    [Fact]
    public void WhatGaveAPersonAwayIsCountedAgainstTheOthers()
    {
        var loud = Person("ann", "WOW ok", "that is GREAT", "NEVER again");
        var tell = Tells.Of(loud, [loud, Person("bob", "Fine by me.", "Not today.", "Maybe so."), Person("cat", "Okay then.")]);
        Assert.Contains("3 of 3 lines, the others 0 of 4", tell, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingIsToldFromTwoLinesOrWhenEverybodyWritesAlike()
    {
        var two = Person("ann", "WOW", "GREAT");
        Assert.Null(Tells.Of(two, [two, Person("bob", "Fine.", "No.", "So.")]));
        var same = Person("ann", "Fine by me.", "Not today.", "Maybe so.");
        Assert.Null(Tells.Of(same, [same, Person("bob", "Sure for me.", "Not now.", "Perhaps so.")]));
    }

    [Fact]
    public void SpeechAndDrawingsAreNotCountedAsWriting()
    {
        var player = Person("ann", "one", "two") with { };
        player = player with { Samples = [.. player.Samples, new Sample(Kind.Say, "", Answer.Of("Spoken.")), new Sample(Kind.Draw, "", Answer.Of([[1, 1, 2, 2]]))] };
        Assert.Equal(["one", "two"], Tells.LinesOf(player));
    }
}
