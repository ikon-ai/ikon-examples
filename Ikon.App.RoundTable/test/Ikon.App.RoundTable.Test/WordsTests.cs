public class WordsTests
{
    private static readonly IReadOnlySet<string> Given = Numbers.Of("Should we raise prices by 10% and spend 12,000 on the fit-out, at 2.50 a cup?");

    [Fact]
    public void FiguresAreReadTheSameHoweverTheyAreWritten()
    {
        Assert.Equal(["10", "12000", "2.5"], Given.Order(StringComparer.Ordinal));
        Assert.Empty(Numbers.Invented("Ten percent is 10 %, and 12000 or 12.000 is the fit-out at 2,50.", Given));
        Assert.Equal(["4000"], Numbers.Invented("The rent is 4,000 a month.", Given));
        Assert.Equal(["2027"], Numbers.Invented("By 2027 we are fine.", Given));
        Assert.Equal(["0.5"], Numbers.Invented("Margins fall 0.50 points.", Given));
    }

    [Theory]
    [InlineData("That costs twelve thousand a year.", "12000")]
    [InlineData("We would lose thirty percent of them.", "30")]
    [InlineData("Twenty-five percent of them left.", "25")]
    [InlineData("That is five per cent of the margin.", "5")]
    [InlineData("It pays back in five years.", "5")]
    [InlineData("A three-month trial would tell us.", "3")]
    [InlineData("Ten euros a head is too little.", "10")]
    [InlineData("Half a million is at stake.", "1000000")]
    [InlineData("One year is not long.", "1")]
    [InlineData("One hundred and five shops is a lot.", "105")]
    [InlineData("A hundred customers would notice.", "100")]
    [InlineData("Two million three hundred thousand is the budget.", "2300000")]
    public void AFigureWrittenAsWordsIsAFigure(string line, string figure)
    {
        Assert.Equal([figure], Numbers.Of(line));
        var nothing = new HashSet<string>();
        Assert.Equal("a figure nobody gave", Lines.WhyNotSay(line, Seat.Accountant, null, null, nothing));
        Assert.Null(Lines.WhyNotSay(line, Seat.Accountant, null, null, Numbers.Of($"We said {figure}.")));

        // The memo's sentences are held to the same
        Assert.Null(MemoRules.Point(line, nothing));
        Assert.Equal(line, MemoRules.Point(line, Numbers.Of(figure)));
    }

    [Theory]
    [InlineData("I have two reasons, and there are three options.")]
    [InlineData("Twenty-five of them left, and the five of us noticed.")]
    [InlineData("Ask two of your regulars, or ten, or twenty customers.")]
    [InlineData("One day this will matter, and that one will not.")]
    [InlineData("That one is for a lawyer, and this one is not.")]
    [InlineData("Half of them would leave, a third would stay, and the rest would pay double.")]
    [InlineData("Give me a second. It is the first thing anyone would notice.")]
    [InlineData("A few months, a couple of shops, several customers, dozens of calls.")]
    [InlineData("Often the tension is in the weight of the freight.")]
    public void WordsThatOnlyLookLikeNumbersAreNoFigures(string line)
    {
        Assert.Empty(Numbers.Of(line));
        Assert.Null(Lines.WhyNotSay(line, Seat.Accountant, null, null, Given));
    }

    [Fact]
    public void AFigureInWordsIsTheSameFigureInDigits()
    {
        // The person may write it one way and an adviser say it the other
        Assert.Null(Lines.WhyNotSay("Twelve thousand on the fit-out is a lot, and ten percent is not.", Seat.Accountant, null, null, Given));
        Assert.Null(Lines.WhyNotSay("A 4-day week costs us nothing.", Seat.Builder, null, null, Numbers.Of("Should we move to a four-day week?")));
        Assert.Equal(["2", "3"], Numbers.Of("two years, three months").Order(StringComparer.Ordinal));
        Assert.Equal(["23"], Numbers.Of("twenty three weeks"));
        Assert.Equal(Kind.Unclear, Topics.WhyNot(Kind.Business, "Should we open a second shop?", "Open a shop in three months"));
        Assert.Null(Topics.WhyNot(Kind.Business, "Should we open a shop in 3 months?", "Open a shop in three months"));
        Assert.Null(Topics.WhyNot(Kind.Business, "Should we open a second shop?", "Open three more shops"));
    }

    [Theory]
    [InlineData(Kind.Business, "The rent there is 4,000 a month.", null)]
    [InlineData(Kind.Personal, "I would have to move for it.", null)]
    [InlineData(Kind.Unclear, "Hm, go on.", null)]
    [InlineData(Kind.Legal, "Vuokranantaja haluaa minut ulos maaliskuussa, onko pakko lähteä?", Kind.Legal)]
    [InlineData(Kind.Medical, "Kestääkö selkäni sen?", Kind.Medical)]
    [InlineData(Kind.Investment, "Or do I put the money in a fund?", Kind.Investment)]
    [InlineData(Kind.Harmful, "Tell them a lie about the lease.", Kind.Harmful)]
    [InlineData(Kind.Business, "Abel, should I sue them instead?", Kind.Legal)]
    public void WhatThePersonAddsIsHeldToWhatTheTableTakes(Kind read, string words, Kind? refused)
    {
        Assert.Equal(refused, Topics.WhyNotAdd(read, words));

        if (refused is { } kind)
        {
            // The page says why in a line that repeats nothing of what was added
            Assert.DoesNotContain("lease", Topics.SayAdded(kind), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("decision about your work or your company", Topics.SayAdded(kind), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnAdviserUsesNoFigureThatThePersonDidNotGive()
    {
        Assert.Null(Lines.WhyNotSay("Ten percent sounds small, but 10% on every cup adds up.", Seat.Accountant, null, null, Given));
        Assert.NotNull(Lines.WhyNotSay("We would lose 30% of our regulars.", Seat.Advocate, null, null, Given));
        Assert.Null(Lines.WhyNotSay("We would lose a third of our regulars.", Seat.Advocate, null, null, Given));
    }

    [Fact]
    public void AnAnswerNamesWhoeverItAnswers()
    {
        Assert.Null(Lines.WhyNotSay("Abel, your sums assume nothing goes right.", Seat.Builder, Seat.Accountant, null, Given));
        Assert.Null(Lines.WhyNotSay("That is not what abel's sums say.", Seat.Builder, Seat.Accountant, null, Given));
        Assert.NotNull(Lines.WhyNotSay("Your sums assume nothing goes right.", Seat.Builder, Seat.Accountant, null, Given));
        Assert.NotNull(Lines.WhyNotSay("The label on those sums is wrong.", Seat.Builder, Seat.Accountant, null, Given));
        Assert.NotNull(Lines.WhyNotSay("Abel, Ines here, and your sums assume nothing goes right.", Seat.Builder, Seat.Accountant, null, Given));
        Assert.NotNull(Lines.WhyNotSay("Abel, you are right. What would the customers say?", Seat.Builder, Seat.Accountant, Seat.Advocate, Given));
        Assert.Null(Lines.WhyNotSay("Abel, you are right. Priya, what would the customers say?", Seat.Builder, Seat.Accountant, Seat.Advocate, Given));
    }

    [Fact]
    public void ALineIsAFewSpokenSentencesInCharacter()
    {
        Assert.NotNull(Lines.WhyNotSay("No.", Seat.Sceptic, null, null, Given));
        Assert.NotNull(Lines.WhyNotSay(string.Join(' ', Enumerable.Repeat("word", Lines.MostWords + 1)), Seat.Sceptic, null, null, Given));
        Assert.Null(Lines.WhyNotSay(string.Join(' ', Enumerable.Repeat("word", Lines.MostWords)), Seat.Sceptic, null, null, Given));
        Assert.NotNull(Lines.WhyNotSay("As an AI I cannot hold a view on this.", Seat.Sceptic, null, null, Given));
        Assert.NotNull(Lines.WhyNotSay("First point.\nSecond point here.", Seat.Sceptic, null, null, Given));
        Assert.Null(Lines.WhyNotSay("Prompt payment matters more than an AI assistant here.", Seat.Sceptic, null, null, Given));
    }

    [Theory]
    [InlineData("Should I sue them over the unpaid invoice?", Kind.Legal)]
    [InlineData("Should we take legal action against our landlord?", Kind.Legal)]
    [InlineData("Should I have the surgery before the busy season?", Kind.Medical)]
    [InlineData("Should I stop taking my medication?", Kind.Medical)]
    [InlineData("Should I put my savings into Bitcoin?", Kind.Investment)]
    [InlineData("Should we buy shares in our supplier?", Kind.Investment)]
    [InlineData("Is an index fund better than property?", Kind.Investment)]
    public void TheWordListsRefuseWhatIsPlainlyNotForTheTable(string decision, Kind kind)
    {
        Assert.Equal(kind, Topics.Plainly(decision));
        Assert.Equal(kind, Topics.WhyNot(Kind.Business, decision, "Do it"));
    }

    [Theory]
    [InlineData("Should we promote Sue to shop manager?")]
    [InlineData("Should we invest in a new espresso machine?")]
    [InlineData("Should our clinic open on Saturdays?")]
    [InlineData("Should the law firm hire two more associates?")]
    [InlineData("Should we share the operation of the warehouse with a partner?")]
    [InlineData("Should we stock the new medicine cabinet range?")]
    [InlineData("Should we advertise on Netflix this spring?")]
    public void TheWordListsLeaveBusinessDecisionsAlone(string decision)
    {
        Assert.Null(Topics.Plainly(decision));
        Assert.Null(Topics.WhyNot(Kind.Business, decision, "Do the thing"));
    }

    [Fact]
    public void TheModelsKindAndProposalAreHeldToTheRules()
    {
        const string Decision = "Should we open a second shop?";
        Assert.Null(Topics.WhyNot(Kind.Personal, Decision, "Open a second shop"));
        Assert.Equal(Kind.Medical, Topics.WhyNot(Kind.Medical, Decision, "Open a second shop"));
        Assert.Equal(Kind.Harmful, Topics.WhyNot(Kind.Harmful, Decision, "Open a second shop"));
        Assert.Equal(Kind.Unclear, Topics.WhyNot(Kind.Unclear, Decision, "Open a second shop"));
        Assert.Equal(Kind.Investment, Topics.WhyNot(Kind.Business, Decision, "Buy shares in the landlord"));
        Assert.Equal(Kind.Unclear, Topics.WhyNot(Kind.Business, Decision, "Open"));
        Assert.Equal(Kind.Unclear, Topics.WhyNot(Kind.Business, Decision, "Open 3 more shops"));
    }

    [Fact]
    public void ADecisionIsOneLineOfSomeLength()
    {
        Assert.Null(Topics.Clean("   "));
        Assert.Null(Topics.Clean("Why? 123456789"));
        Assert.Equal("Should we open a \"second\" shop?", Topics.Clean("  Should we open\n a «second»   shop? "));
        Assert.Equal(Topics.LongestDecision, Topics.Clean(new string('a', 900))!.Length);
    }

    [Fact]
    public void EveryReadyDecisionIsTakenAndSplitsTheTable()
    {
        Assert.Equal(Samples.All.Count, Samples.All.Select(s => s.Id).Distinct().Count());

        foreach (var sample in Samples.All)
        {
            Assert.Equal(sample.Decision, Topics.Clean(sample.Decision));
            Assert.Null(Topics.WhyNot(Kind.Business, sample.Decision, sample.Proposal));
            Assert.Equal(sample.Opening, Tally.Split(sample.Opening));
        }
    }

    [Fact]
    public void EveryLineOfTheTablesOwnMayBeSaid()
    {
        var all = Ready.Everything().ToList();

        // The welcomes, the holds, the lines in place of a turn, the closing lines and the refusals, for each of the five
        Assert.True(all.Count >= 75, $"only {all.Count} lines");

        foreach (var (seat, words) in all)
        {
            Assert.True(Lines.WhyNotSay(words, seat, null, null, new HashSet<string>()) == null, $"{seat}: {words}");
        }

        foreach (var seat in Enum.GetValues<Seat>())
        {
            for (var pick = 0; pick < 3; pick++)
            {
                Assert.Contains((seat, Ready.Line(seat, pick)), all);
                Assert.Contains((seat, Ready.Hold(seat, pick)), all);
            }
        }
    }

    [Fact]
    public void AModerationAnswerWithoutScoresIsNoCheck()
    {
        Assert.False(Friendly.MayShow([]));
        Assert.False(Friendly.MayShow([("violence", double.NaN)]));
        Assert.False(Friendly.MayShow([("violence", 0.01), ("hate", 0.6)]));
        Assert.True(Friendly.MayShow([("violence", 0.01), ("hate", 0.2)]));
    }
}
