public class MemoTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 26, 9, 0, 0, TimeSpan.Zero);

    private static Debate Argued(int[] opening, bool isMoved = false)
    {
        var debate = new Debate("Should we raise prices by 10% in January?", "Raise prices by 10% in January", opening, 3);

        while (debate.Phase == Phase.Opening)
        {
            var seat = debate.Next();
            debate.Take(seat, "An opening.", 0);
        }

        var first = debate.Next();
        debate.Take(first, "A turn.", debate.Stances[(int)first]);

        if (isMoved)
        {
            var second = debate.Next();
            var before = debate.Stances[(int)second];
            debate.Take(second, "You have a point.", before > 0 ? before - 1 : before + 1, Table.Of(first).Key);
        }

        return debate;
    }

    private static MemoForm Form() => new()
    {
        Agree = ["A price rise has to come with a reason customers can see.", "January is the right month if it happens at all."],
        WhyFor = "The margin cannot wait for another year.",
        WhyAgainst = "Regulars who stretch to pay will leave.",
        Sceptic = "Proof that regulars stayed after the last rise.",
        Builder = "A trial in one shop that loses customers.",
        Accountant = "Costs falling enough to protect the margin without it.",
        Advocate = "Regulars saying they would stay at 10% more.",
        LongView = "A cheaper rival opening nearby.",
        First = "Ask your regulars what they would do at 10% more.",
    };

    [Fact]
    public void TheMemoKeepsWhatWasWrittenAndCountsFromTheRecord()
    {
        var debate = Argued([-1, 1, 2, -2, 1], isMoved: true);
        var memo = MemoRules.Build(debate, Form(), At);
        Assert.True(memo.IsWritten);
        Assert.Equal(Tally.Headline(debate.Stances), memo.Headline);
        Assert.Equal(2, memo.Agree.Count);
        Assert.Equal("Ask your regulars what they would do at 10% more.", memo.First);
        Assert.Equal("A trial in one shop that loses customers.", memo.Stands[(int)Seat.Builder].Mind);
        Assert.Equal([-1, 1, 2, -2, 1], memo.Stands.Select(s => s.Opened));
        Assert.Equal(debate.Stances, memo.Stands.Select(s => s.Stance));
        var moved = Assert.Single(memo.Moved);
        var move = debate.Moves[0];
        Assert.Contains(Table.Of(move.Who).Name, moved, StringComparison.Ordinal);
        Assert.Contains(Table.OfKey(move.By)!.Name, moved, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutAWriterTheMemoIsTheTablesOwn()
    {
        var debate = Argued([-1, 1, 2, -2, 1]);
        var memo = MemoRules.Build(debate, null, At);
        Assert.False(memo.IsWritten);
        Assert.Empty(memo.Agree);
        Assert.Equal(MemoRules.NoFirst, memo.First);
        Assert.Equal(Enum.GetValues<Seat>().Select(Ready.Mind), memo.Stands.Select(s => s.Mind));

        // Who is on which side comes from the tally, with or without a writer
        Assert.True(memo.IsSplit);
        Assert.Equal([(MemoRules.For, "builder accountant longview", ""), (MemoRules.Against, "sceptic advocate", "")], memo.Sides.Select(s => (s.Name, string.Join(' ', s.Who.Select(w => Table.Of(w).Key)), s.Why)));
    }

    [Fact]
    public void ASentenceWithAFigureNobodyGaveIsNotInTheMemo()
    {
        var form = Form();
        form.Agree.Add("A rise of 15% would be too much.");
        form.Builder = "Losing 200 customers in a month.";
        form.First = "Find out whether 4 in 10 regulars would leave.";
        var memo = MemoRules.Build(Argued([-1, 1, 2, -2, 1]), form, At);
        Assert.Equal(2, memo.Agree.Count);
        Assert.Equal(Ready.Mind(Seat.Builder), memo.Stands[(int)Seat.Builder].Mind);
        Assert.Equal(MemoRules.NoFirst, memo.First);
        Assert.False(memo.IsWritten);
    }

    [Fact]
    public void ATableOnOneSideHasNoSplitWhateverWasWritten()
    {
        var debate = Argued([1, 1, 2, -1, 1], isMoved: false);
        var form = Form();
        var split = MemoRules.Build(debate, form, At);
        Assert.True(split.IsSplit);
        Assert.Equal([form.WhyFor, form.WhyAgainst], split.Sides.Select(s => s.Why));
        Assert.Equal([Seat.Advocate], split.Sides[1].Who);

        // Priya is the only one against. Once she is undecided, nobody is
        debate.Hear("Our regulars told us they would stay.");
        var seat = debate.Next();
        var steps = 0;

        while (seat != Seat.Advocate)
        {
            Assert.True(++steps < 100, "the advocate never gets a turn");
            debate.Take(seat, "A turn.", debate.Stances[(int)seat]);
            seat = debate.Next();
        }

        debate.Take(Seat.Advocate, "That changes it.", 0, debate.HeardSince(Seat.Advocate).First());
        Assert.Equal(0, debate.Stances[(int)Seat.Advocate]);
        var agreed = MemoRules.Build(debate, form, At);
        Assert.False(agreed.IsSplit);
        Assert.Equal([MemoRules.For, MemoRules.Undecided], agreed.Sides.Select(s => s.Name));
        Assert.DoesNotContain(agreed.Sides, s => s.Why == form.WhyAgainst);
    }

    [Fact]
    public void AReasonThatPutsAnAdviserOnTheWrongSideIsNotInTheMemo()
    {
        var debate = Argued([-1, 1, 2, -2, 1]);
        var form = Form();
        form.WhyFor = "Ines and Marlow think the margin cannot wait.";
        form.WhyAgainst = "Priya expects regulars to leave.";
        var memo = MemoRules.Build(debate, form, At);
        Assert.Equal("", memo.Sides[0].Why);
        Assert.Equal(form.WhyAgainst, memo.Sides[1].Why);
        Assert.False(memo.IsWritten);
    }

    [Fact]
    public void TheMemoSaysSoWheneverASentenceWasLeftOutOrReplaced()
    {
        static bool IsWritten(Action<MemoForm> change)
        {
            var form = Form();
            change(form);
            return MemoRules.Build(Argued([-1, 1, 2, -2, 1]), form, At).IsWritten;
        }

        Assert.True(IsWritten(_ => { }));
        Assert.False(IsWritten(form => form.Agree.Add("A rise of 15% would be too much.")));
        Assert.False(IsWritten(form => form.Builder = "Losing 200 customers in a month."));
        Assert.False(IsWritten(form => form.LongView = ""));
        Assert.False(IsWritten(form => form.WhyAgainst = "By 2031 the regulars will have left."));
        Assert.False(IsWritten(form => form.First = ""));

        // Nothing failed here: the same point twice is one point, a fourth is one too many, and a model may have no point of agreement or no reason for a side
        Assert.True(IsWritten(form => form.Agree.Add(form.Agree[0])));
        Assert.True(IsWritten(form => form.Agree.AddRange(["A third point of agreement.", "A fourth point of agreement."])));
        Assert.True(IsWritten(form => form.Agree.Clear()));
        Assert.True(IsWritten(form => form.WhyFor = ""));
    }

    [Fact]
    public void ASentenceThatCallsAnAdviserHeOrSheIsReplaced()
    {
        var form = Form();
        form.Sceptic = "Reorder records would change her mind.";
        form.Builder = "A trial that loses customers would change his mind.";
        form.Accountant = "Costs falling far enough would change their mind.";
        form.Agree = ["Ines said she would start small.", "A customer and her budget come first.", "The sheriff and the theatre are no pronouns."];
        var memo = MemoRules.Build(Argued([-1, 1, 2, -2, 1]), form, At);
        Assert.Equal(Ready.Mind(Seat.Sceptic), memo.Stands[(int)Seat.Sceptic].Mind);
        Assert.Equal(Ready.Mind(Seat.Builder), memo.Stands[(int)Seat.Builder].Mind);
        Assert.Equal(form.Accountant, memo.Stands[(int)Seat.Accountant].Mind);

        // Elsewhere "her" may be a customer, so only a sentence that names an adviser is held to it
        Assert.Equal(["A customer and her budget come first.", "The sheriff and the theatre are no pronouns."], memo.Agree);
        Assert.False(memo.IsWritten);
    }

    [Fact]
    public void OnlyTheOwnerOfAMemoIsYou()
    {
        var byPerson = MemoRules.Tell(new Move(7, Seat.Sceptic, -2, -1, Table.You));
        var byAdviser = MemoRules.Tell(new Move(8, Seat.Builder, 2, 1, "accountant"));
        Assert.Equal("Marlow moved from against to leaning against after you spoke.", byPerson);
        Assert.Equal(byPerson, MemoRules.ForReader(byPerson, isOwner: true));
        Assert.Equal("Marlow moved from against to leaning against after the person who asked spoke.", MemoRules.ForReader(byPerson, isOwner: false));
        Assert.Equal(byAdviser, MemoRules.ForReader(byAdviser, isOwner: false));

        // Somebody who reads a memo by its link told the advisers nothing
        Assert.DoesNotContain("you", MemoRules.Source(isOwner: false), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("you told them", MemoRules.Source(isOwner: true), StringComparison.Ordinal);
    }

    [Fact]
    public void TheMemoHasAtMostThreePointsOfSensibleLength()
    {
        var form = Form();
        form.Agree = ["First point of agreement.", "Second point of agreement.", "Second point of agreement.", "Third point of agreement.", "Fourth point of agreement.", new string('x', MemoRules.LongestPoint + 1), "Short"];
        var memo = MemoRules.Build(Argued([-1, 1, 2, -2, 1]), form, At);
        Assert.Equal(["First point of agreement.", "Second point of agreement.", "Third point of agreement."], memo.Agree);
    }

    [Fact]
    public void AMemoSurvivesTheDatabase()
    {
        var memo = MemoRules.Build(Argued([-1, 1, 2, -2, 1], isMoved: true), Form(), At);
        var read = JsonSerializer.Deserialize<Memo>(JsonSerializer.Serialize(memo, Stored.Json), Stored.Json)!;
        Assert.Equal(memo.Headline, read.Headline);
        Assert.Equal(memo.Stands, read.Stands);
        Assert.Equal(memo.Moved, read.Moved);
        Assert.Equal(memo.Sides.Select(s => (s.Name, s.Why)), read.Sides.Select(s => (s.Name, s.Why)));
        Assert.Equal(memo.Sides.SelectMany(s => s.Who), read.Sides.SelectMany(s => s.Who));
        Assert.Equal(memo.IsSplit, read.IsSplit);

        // A row that an earlier version wrote, without the sides, is still a memo that a page can show
        var old = JsonSerializer.Deserialize<Memo>("""{"decision":"d","proposal":"p","headline":"h","first":"f"}""", Stored.Json)!.Whole();
        Assert.False(old.IsSplit);
        Assert.Empty(old.Sides);
        Assert.Empty(old.Agree);
        Assert.Empty(old.Stands);
        Assert.Equal(memo.At, read.At);
    }
}
