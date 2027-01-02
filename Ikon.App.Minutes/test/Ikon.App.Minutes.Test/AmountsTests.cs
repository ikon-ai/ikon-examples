public class AmountsTests
{
    /// <summary>What the recognizer really wrote for these words.</summary>
    [Theory]
    [InlineData("The small one costs 300, the middle $1,500.", "The small one costs 300, the middle one 500.", "500|1,500")]
    [InlineData("The big $1.90, the small $1.20.", "The big one 90, the small one 20.", "90|1.90 20|1.20")]
    [InlineData("The first one, 200. The second one, 40.", "The first one, 200. The second one, 40.", "")]
    [InlineData("The rent is 1,500 a month.", "The rent is 1,500 a month.", "")]
    [InlineData("The truck is a 140.", "The truck is a 140.", "")]
    [InlineData("This 1,500 is too much.", "This one 500 is too much.", "500|1,500")]
    [InlineData("The deposit 1,500, please.", "The deposit 1,500, please.", "1,500|500")]
    [InlineData("The middle 100.", "The middle 100.", "")]
    public void ASwallowedOneIsADoubt(string heard, string text, string doubts) => AssertHeard(Amounts.Hear("", heard, [], "", "en"), text, doubts);

    [Fact]
    public void AThousandThatWasHeardIsNoSwallowedOne() =>
        AssertHeard(Amounts.Hear("", "The small 1,500.", ["The small one thousand five"], "", "en"), "The small 1,500.", "");

    [Fact]
    public void OnlyEnglishSwallowsItsOne() => AssertHeard(Amounts.Hear("", "The middle 1,500.", [], "", "de"), "The middle 1,500.", "");

    [Fact]
    public void TheWordBeforeTheNumberCanBeInTheSentenceSoFar() => AssertHeard(Amounts.Hear("And the big ", "1,900.", [], "", "en"), "one 900.", "900|1,900");

    [Theory]
    [InlineData("Do we need fifty", "Do we need 15 boxes or 50?", "15|50")]
    [InlineData("Do we need fifteen", "Do we need 15 boxes or 50?", "")]
    [InlineData("We need 13", "We need 30.", "30|13")]
    [InlineData("We need twenty", "We need 25.", "")]
    [InlineData("It costs four", "It costs 420.", "")]
    public void AnotherNumberOnTheWayIsADoubtWhenTheTwoSoundAlike(string draft, string heard, string doubts) =>
        AssertHeard(Amounts.Hear("", heard, [draft], "", "en"), heard, doubts);

    [Theory]
    [InlineData("That is $500.", "", "That is 500.", "500|$500")]
    [InlineData("That is $500.", "$", "That is $500.", "")]
    [InlineData("In dollars it is $500.", "", "In dollars it is $500.", "")]
    [InlineData("That is $500.", "€", "That is 500.", "500|$500")]
    [InlineData("We pay €200.50.", "", "We pay €200.50.", "")]
    public void ADollarCountsOnlyWhenSomebodyNamedIt(string heard, string named, string text, string doubts) =>
        AssertHeard(Amounts.Hear("", heard, [], named, "en"), text, doubts);

    [Theory]
    [InlineData("It costs 300 euros.", "€")]
    [InlineData("Se maksaa 300 euroa.", "€")]
    [InlineData("Europe has 300 of them.", "")]
    [InlineData("Son 300 dólares.", "$")]
    public void ACurrencyIsNamedByItsWord(string text, string signs) => Assert.Equal(signs, Amounts.NamedIn(text));

    [Fact]
    public void TheAiWritesNoCurrencyThatNobodyNamed()
    {
        var call = Talk.Between("Anna").Says("Anna", "The small one costs 300");
        var sheet = new Piece("a", Kind.Text, "Offer");

        Assert.Equal("It costs 300.", Table.Written(call, sheet, "It costs $300.", [], []).Body);
        Assert.Equal("It costs €300.", Table.Written(call.Says("Anna", "In euros"), sheet, "It costs €300.", [], []).Body);
    }

    [Theory]
    [InlineData("en", "We come on Thursday the 11th of June at 10:30.", "Thursday the 11th of June|10:30")]
    [InlineData("en", "The rest follows on the seventeenth of January.", "seventeenth of January")]
    [InlineData("en", "It may cost two hundred and forty, or 15%.", "two hundred and forty|15%")]
    [InlineData("en", "One of the vans is new.", "")]
    [InlineData("en", "[Which day?] or 5 March", "5 March")]
    [InlineData("fi", "Lähetämme sen torstaina 12. kesäkuuta.", "torstaina 12. kesäkuuta")]
    [InlineData("de", "Wir kommen am Donnerstag um 9:30.", "Donnerstag|9:30")]
    public void AmountsDatesAndTimesAreFound(string language, string text, string expected) =>
        Assert.Equal(expected.Split('|', StringSplitOptions.RemoveEmptyEntries), Times.In(text, language).Select(t => text.Substring(t.Start, t.Length)));

    [Fact]
    public void AMarkLeadsToTheLineThatSaidIt()
    {
        var call = Talk.Between("Anna", "Ben").Says("Anna", "The van costs 80").Says("Ben", "Torstaina sitten").Says("Anna", "Good");
        call = Rules.Write(call, "a", "", 1, new Piece("a", Kind.Text, "Plan", Body: "80 on Thursday, and 7 more", Lines: [.. call.Lines.Select(l => l.Number)]));

        Assert.Equal(["The van costs 80", "Torstaina sitten"], Amounts.In(call, call.Find("a")!).Select(m => m.Line.Text));
    }

    [Fact]
    public void ANumberThatSomebodyElseSaidWithoutADoubtIsNoDoubt()
    {
        var call = Heard("The middle $1,500.");
        Assert.NotNull(Assert.Single(Marks(call)).Doubt);

        var mine = call.Lines[^1];
        var before = mine with { Number = 0, PersonId = "ben", Name = "Ben", Text = "I pay 500", Doubts = [] };
        var both = call with { Lines = [before, mine], Pieces = [call.Find("a")! with { Lines = [0, mine.Number] }] };
        Assert.Null(Assert.Single(Marks(both)).Doubt);
    }

    [Fact]
    public void TheOtherReadingReplacesTheNumberEverywhereItCameFrom()
    {
        var call = Heard("The middle $1,500.");
        var mark = Marks(call)[0];
        var other = Rules.Settle(call, mark.Line.Number, mark.Doubt!, true, "anna", 2);

        Assert.Equal("It costs 1,500, not 50", other.Find("a")!.Body);
        Assert.Equal("The middle 1,500.", other.Lines[^1].Text);
        Assert.Null(Marks(other)[0].Doubt);
        Assert.Equal(call.Find("a")!.Body, Rules.Undo(other, other.Changes[^1].Number, "anna", 3).Find("a")!.Body);

        var same = Rules.Settle(call, mark.Line.Number, mark.Doubt!, false, "anna", 2);
        Assert.Equal(call.Find("a")!.Body, same.Find("a")!.Body);
        Assert.Null(Marks(same)[0].Doubt);
    }

    [Fact]
    public void AConfirmedCurrencySettlesTheOtherAmountsToo()
    {
        var call = Heard("That is $500.");
        (var text, var doubts) = Amounts.Hear("", "And $300 more.", [], call.Currencies, "en");
        call = Rules.Say(call, "ben", text, 9, 10, doubts).Call;
        var mark = Marks(call)[0];
        var settled = Rules.Settle(call, mark.Line.Number, mark.Doubt!, true, "anna", 2);

        Assert.Equal("$", settled.Currencies);
        Assert.Equal(["That is $500.", "And $300 more."], settled.Lines.Select(l => l.Text));
        Assert.All(settled.Lines, l => Assert.Empty(l.Doubts));
    }

    [Fact]
    public void ARefusedTextTakesItsEmptySheetAwayAndLeavesAFinishedOne()
    {
        var empty = Rules.Write(Talk.Between("Anna"), "a", "", 1, new Piece("a", Kind.Text, "Letter"));
        var written = Rules.Write(empty, "a", "", 2, empty.Find("a")! with { Body = "Hello" });

        Assert.Empty(Rules.LeaveOut(empty, "a", 3).Pieces);
        Assert.Equal("Hello", Rules.LeaveOut(written, "a", 3).Find("a")!.Body);
        Assert.True(Rules.LeaveOut(written, "a", 3).HasLeftOut);
    }

    [Theory]
    [InlineData("harassment", 0.4, true)]
    [InlineData("harassment", 0.7, false)]
    [InlineData("hate", 0.4, false)]
    [InlineData("a category that is new", 0.4, false)]
    public void AComplaintPassesAndHateDoesNot(string category, double score, bool isFine) => Assert.Equal(isFine, Moderation.IsFine([("violence", 0.1), (category, score)]));

    /// <summary>A call where Anna's sum was heard in this way and stands in a text.</summary>
    private static Call Heard(string heard)
    {
        var (text, doubts) = Amounts.Hear("", heard, [], "", "en");
        var (call, line) = Rules.Say(Talk.Between("Anna", "Ben"), "anna", text, 1, 3, doubts);
        return Rules.Write(call, "a", "", 1, new Piece("a", Kind.Text, "Offer", Body: "It costs 500, not 50", Lines: [line!.Number]));
    }

    private static IReadOnlyList<Mark> Marks(Call call) => Amounts.In(call, call.Find("a")!);

    private static void AssertHeard((string Text, ImmutableList<Doubt> Doubts) heard, string text, string doubts)
    {
        Assert.Equal(text, heard.Text);
        Assert.Equal(doubts, string.Join(" ", heard.Doubts.Select(d => $"{d.Shown}|{d.Other}")));
    }
}
