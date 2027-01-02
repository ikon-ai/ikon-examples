public class DebateTests
{
    private static readonly int[] Shop = [-2, 2, -1, 1, 1];

    private static Debate New(int seed = 1, int[]? opening = null) => new("Should we open a second shop?", "Open a second shop", opening ?? Shop, seed);

    /// <summary>Plays the opening with each adviser's own line.</summary>
    private static Debate Opened(int seed = 1, int[]? opening = null)
    {
        var debate = New(seed, opening);

        while (debate.Phase == Phase.Opening)
        {
            var seat = debate.Next();
            debate.Take(seat, "An opening.", debate.Stances[(int)seat]);
        }

        return debate;
    }

    private static Said Speak(Debate debate, int? claimed = null, string? movedBy = null, Seat? asks = null)
    {
        var seat = debate.Next();
        return debate.Take(seat, "A turn.", claimed ?? debate.Stances[(int)seat], movedBy, asks);
    }

    [Fact]
    public void EveryTableOpensWithSomebodyForAndSomebodyAgainst()
    {
        for (var code = 0; code < 3125; code++)
        {
            int[] wanted = [code % 5 - 2, code / 5 % 5 - 2, code / 25 % 5 - 2, code / 125 % 5 - 2, code / 625 % 5 - 2];
            var split = Tally.Split(wanted);
            Assert.Contains(split, s => s > 0);
            Assert.Contains(split, s => s < 0);

            if (wanted.Any(s => s > 0) && wanted.Any(s => s < 0))
            {
                Assert.Equal(wanted, split);
            }
        }
    }

    [Fact]
    public void ATableThatAgreesGetsItsDissentFromTheTemperamentThatLeansThatWay()
    {
        Assert.Equal([-1, 2, 2, 2, 2], Tally.Split([2, 2, 2, 2, 2]));
        Assert.Equal([-2, 1, -2, -2, -2], Tally.Split([-2, -2, -2, -2, -2]));
        Assert.Equal([-1, 1, 0, 0, 0], Tally.Split([0, 0, 0, 0, 0]));
        Assert.Equal([-2, 2, -1, 1, 1], Tally.Split([-9, 9, -1, 1, 1]));
    }

    [Fact]
    public void TheOpeningHearsEverybodyOnceAndStartsWithTheTwoSides()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var random = new Random(seed);
            var debate = New(seed, [.. Enumerable.Range(0, 5).Select(_ => random.Next(-2, 3))]);
            var order = debate.OpeningOrder;
            Assert.Equal(5, order.Distinct().Count());
            Assert.True(debate.Stances[(int)order[0]] * debate.Stances[(int)order[1]] < 0, "the first two speakers are on opposite sides");
            var spoke = new List<Seat>();

            while (debate.Phase == Phase.Opening)
            {
                spoke.Add(debate.Next());
                debate.Take(spoke[^1], "An opening.", 0);
            }

            Assert.Equal(order, spoke);
            Assert.Equal(Phase.Arguing, debate.Phase);
        }
    }

    [Fact]
    public void NoAdviserMovesAnotherWhileTheTableOpens()
    {
        var debate = New();
        var first = debate.Next();
        debate.Take(first, "An opening.", 0);
        var second = debate.Next();
        debate.Take(second, "An opening.", -debate.Stances[(int)second], Table.Of(first).Key);
        Assert.Empty(debate.Moves);
        Assert.Equal(Tally.Split(Shop), debate.Stances);
    }

    [Fact]
    public void OnlyTheAdviserWhoseTurnItIsMaySpeak()
    {
        var debate = New();
        var other = Enum.GetValues<Seat>().First(s => s != debate.Next());
        Assert.Throws<InvalidOperationException>(() => debate.Take(other, "Me first.", 0));
    }

    [Fact]
    public void NobodySpeaksTwiceInARowAndEverybodyGetsAFairShare()
    {
        for (var seed = 0; seed < 300; seed++)
        {
            var random = new Random(seed);
            var debate = Opened(seed);
            Seat? last = debate.Record[^1].Who;
            var steps = 0;

            while (!debate.ShouldEnd(TimeSpan.Zero))
            {
                Assert.True(++steps < 100, "the debate never ends");
                var seat = debate.Next();
                Assert.NotEqual(last, seat);
                var asks = random.Next(3) == 0 ? (Seat?)random.Next(5) : null;
                var heard = debate.HeardSince(seat).ToList();
                debate.Take(seat, "A turn.", random.Next(-2, 3), heard.Count > 0 && random.Next(2) == 0 ? heard[random.Next(heard.Count)] : null, asks);
                last = seat;
            }

            var turns = Enum.GetValues<Seat>().Select(debate.TurnsOf).ToList();
            Assert.True(turns.Max() - turns.Min() <= 2, $"seed {seed}: {string.Join(' ', turns)}");
            Assert.InRange(debate.ArguingSoFar, Debate.LeastArguingTurns, Debate.ArguingTurns);
        }
    }

    [Fact]
    public void AQuestionIsAnsweredByWhoeverWasAsked()
    {
        var debate = Opened();
        var speaker = debate.Next();
        var asked = Enum.GetValues<Seat>().First(s => s != speaker && s != debate.Record[^1].Who);
        debate.Take(speaker, "A question.", debate.Stances[(int)speaker], asks: asked);
        Assert.Equal(asked, debate.Next());
        Assert.Equal(speaker, debate.Answering(asked));
    }

    [Fact]
    public void TwoAdvisersDoNotKeepTheTableToThemselves()
    {
        var debate = Opened();
        var one = debate.Next();
        var other = Enum.GetValues<Seat>().First(s => s != one);
        debate.Take(one, "A question.", debate.Stances[(int)one], asks: other);
        debate.Take(other, "And back.", debate.Stances[(int)other], asks: one);
        debate.Take(one, "And again.", debate.Stances[(int)one], asks: other);
        var next = debate.Next();
        Assert.NotEqual(one, next);
        Assert.NotEqual(other, next);
    }

    [Fact]
    public void WhoeverThePersonNamesAnswersThemEvenWhenTheyWereCutShort()
    {
        var debate = Opened();
        var speaking = Speak(debate);
        debate.Cut(speaking.Number);
        debate.Hear($"{Table.Of(speaking.Who!.Value).Name}, the rent there is 4,000 a month.");
        Assert.True(debate.Record[^2].IsCut);
        Assert.Equal(speaking.Who, debate.Next());
        Assert.Null(debate.Answering(speaking.Who!.Value));

        var other = Opened();
        var last = Speak(other);
        other.Hear("The lease would run five years.");
        Assert.NotEqual(last.Who, other.Next());
    }

    [Fact]
    public void AnAdviserNamedDuringTheOpeningAnswersAtOnceAndTheOpeningGoesOn()
    {
        var debate = New();
        var first = debate.Next();
        debate.Take(first, "An opening.", 0);
        debate.Hear($"{Table.Of(first).Name}, we already have a site in mind.");
        Assert.Equal(first, debate.Next());
        Assert.True(debate.AnswersPerson(first));
        Assert.Null(debate.Answering(first));

        // While the table opens, another adviser moves nobody, but the person's own words do
        var before = debate.Stances[(int)first];
        var claimed = before > 0 ? before - 1 : before + 1;
        Assert.Equal((before, null), debate.Stand(first, claimed, null));
        Assert.Equal((claimed, Table.You), debate.Stand(first, claimed, Table.You));
        debate.Take(first, "That changes it for me.", claimed, Table.You);
        Assert.Equal(new Move(3, first, before, claimed, Table.You), Assert.Single(debate.Moves));
        Assert.Null(debate.Owed);

        // Somebody who has not opened yet opens early when the person names them
        var late = debate.OpeningOrder[3];
        debate.Hear($"And {Table.Of(late).Name}?");
        Assert.Equal(late, debate.Next());
        debate.Take(late, "An opening.", 0);
        Assert.Equal(debate.OpeningOrder[1], debate.Next());
        Assert.Equal(late, debate.Answering(debate.OpeningOrder[1]));

        while (debate.Phase == Phase.Opening)
        {
            Assert.False(debate.ShouldEnd(TimeSpan.FromHours(1)));
            debate.Take(debate.Next(), "An opening.", 0);
        }

        Assert.Equal(6, debate.Turns);
        Assert.Equal(0, debate.ArguingSoFar);
        Assert.Single(debate.Moves);
        Assert.All(Enum.GetValues<Seat>(), seat => Assert.True(debate.TurnsOf(seat) >= 1));
    }

    [Fact]
    public void AnOpenerAnswersAPersonWhoNamesNobody()
    {
        var debate = New();
        debate.Take(debate.Next(), "An opening.", 0);
        debate.Hear("We already have a site in mind.");
        var second = debate.Next();
        Assert.Equal(debate.OpeningOrder[1], second);
        Assert.True(debate.AnswersPerson(second));
        Assert.Null(debate.Answering(second));
        debate.Take(second, "An opening.", 0);
        Assert.False(debate.AnswersPerson(debate.Next()));
    }

    [Fact]
    public void ThePersonCanCallAnAdviserByRole()
    {
        Assert.Equal(Seat.Accountant, Table.Find("What does the accountant make of that?"));
        Assert.Equal(Seat.LongView, Table.Find("I want the long view on this"));
        Assert.Equal(Seat.Sceptic, Table.Find("marlowe you are wrong"));
        Assert.Equal(Seat.Builder, Table.Find("Abelard said so, but Inez, what would you build?"));
        Assert.Null(Table.Find("We have a long lease and a good view."));
        Assert.Null(Table.Find("The label is ready."));
    }

    [Fact]
    public void WhoeverWouldAnswerThePersonIsWhoAnswersOnceTheyAreHeard()
    {
        string[] added = ["The lease would run five years.", "Priya, what do the regulars say?", "What does the accountant make of that?", "And the long view?"];

        for (var seed = 0; seed < 200; seed++)
        {
            var random = new Random(seed);
            var debate = New(seed);

            // Somewhere in the opening or in the arguing, with a question in the air or not
            for (var turns = random.Next(0, 9); turns > 0; turns--)
            {
                Speak(debate, asks: random.Next(3) == 0 ? (Seat?)random.Next(5) : null);
            }

            var words = added[seed % added.Length];
            var would = debate.WouldAnswer(words);
            debate.Hear(words);
            Assert.Equal(would, debate.Next());
            Assert.True(debate.AnswersPerson(would));
        }
    }

    [Fact]
    public void AnOrdinaryWordNamesNobody()
    {
        Assert.Null(Table.Find("We are able to wait a year."));
        Assert.Null(Table.Find("Nobody was ABLE to build it, and the view is long."));
        Assert.Equal(Seat.Accountant, Table.Find("Are we able to wait, Abel?"));

        // Somebody who is able to do something has not asked the accountant, so the turn goes on by the table's own order
        var debate = Opened();
        var last = Speak(debate);
        debate.Hear("We are able to wait a year.");
        Assert.Null(debate.Owed);
        Assert.NotEqual(last.Who, debate.Next());
    }

    [Fact]
    public void WrapUpWaitsForTheOpeningAndIsOverOnceTheMemoIsWritten()
    {
        var debate = New();
        var opening = debate.WhyNotWrapUp();
        Assert.NotNull(opening);
        debate = Opened();
        Assert.Null(debate.WhyNotWrapUp());
        debate.Close();
        var closed = debate.WhyNotWrapUp();
        Assert.NotNull(closed);

        // The page shows the reason on the button, so a table that writes its memo must not say that it still opens
        Assert.NotEqual(opening, closed);
    }

    [Fact]
    public void AChangeOfMindNeedsSomebodyElseWhoHasSpokenSince()
    {
        IReadOnlySet<string> heard = new HashSet<string> { "builder", Table.You };
        Assert.Equal((-1, "builder"), Tally.Step(-2, 2, "builder", Seat.Sceptic, heard));
        Assert.Equal((-1, "builder"), Tally.Step(-2, -1, "Ines", Seat.Sceptic, heard));
        Assert.Equal((-1, Table.You), Tally.Step(-2, 0, "You", Seat.Sceptic, heard));
        Assert.Equal((-2, null), Tally.Step(-2, 0, "", Seat.Sceptic, heard));
        Assert.Equal((-2, null), Tally.Step(-2, 0, "accountant", Seat.Sceptic, heard));
        Assert.Equal((-2, null), Tally.Step(-2, 0, "sceptic", Seat.Sceptic, new HashSet<string> { "sceptic" }));
        Assert.Equal((-2, null), Tally.Step(-2, 0, "somebody", Seat.Sceptic, heard));
        Assert.Equal((1, null), Tally.Step(1, 1, "builder", Seat.Sceptic, heard));
        Assert.Equal((2, "builder"), Tally.Step(1, 9, "builder", Seat.Sceptic, heard));
    }

    [Fact]
    public void AMoveGoesOnTheRecordWithWhoCausedIt()
    {
        var debate = Opened();
        var first = Speak(debate);
        var seat = debate.Next();
        var before = debate.Stances[(int)seat];
        var claimed = before > 0 ? before - 1 : before + 1;
        var said = debate.Take(seat, "You have a point.", claimed, Table.Of(first.Who!.Value).Key);
        var move = Assert.Single(debate.Moves);
        Assert.Equal(new Move(said.Number, seat, before, claimed, Table.Of(first.Who!.Value).Key), move);
        Assert.Equal(claimed, debate.Stances[(int)seat]);

        // The person has said nothing, so nobody can have been moved by them
        var next = debate.Next();
        var stays = debate.Stances[(int)next];
        debate.Take(next, "I am moved.", stays > 0 ? stays - 1 : stays + 1, Table.You);
        Assert.Single(debate.Moves);
        Assert.Equal(stays, debate.Stances[(int)next]);
    }

    [Fact]
    public void ATableOwnLineNeverMovesAnybody()
    {
        var debate = Opened();
        var first = Speak(debate);
        var seat = debate.Next();
        var before = debate.Stances[(int)seat];
        debate.Take(seat, Ready.Line(seat, 0), before > 0 ? before - 1 : before + 1, Table.Of(first.Who!.Value).Key, isStock: true);
        Assert.Empty(debate.Moves);
    }

    [Fact]
    public void TheTableDoesNotStopWhileItOpensOrWhileThePersonWaits()
    {
        var debate = New();
        Assert.False(debate.ShouldEnd(TimeSpan.FromHours(1)));
        debate = Opened();

        for (var i = 0; i < Debate.ArguingTurns; i++)
        {
            Speak(debate);
        }

        Assert.True(debate.ShouldEnd(TimeSpan.Zero));
        debate.Hear("One more fact.");
        Assert.False(debate.ShouldEnd(TimeSpan.FromHours(1)));
        Speak(debate);
        Assert.False(debate.ShouldEnd(TimeSpan.Zero));
        Speak(debate);
        Assert.True(debate.ShouldEnd(TimeSpan.Zero));
    }

    [Fact]
    public void TheTableSettlesWhenFourTurnsMoveNobody()
    {
        var debate = Opened();
        var first = Speak(debate);
        var seat = debate.Next();
        var before = debate.Stances[(int)seat];
        debate.Take(seat, "You have a point.", before > 0 ? before - 1 : before + 1, Table.Of(first.Who!.Value).Key);
        Assert.Single(debate.Moves);

        // Turns 3 to 5 of the arguing: the move was in turn 2, which is still among the last four after turn 5
        for (var i = 0; i < 3; i++)
        {
            Speak(debate);
            Assert.False(debate.ShouldEnd(TimeSpan.Zero));
        }

        Speak(debate);
        Assert.True(debate.ShouldEnd(TimeSpan.Zero));
    }

    [Fact]
    public void TheClockEndsADebateThatHasOpened()
    {
        var debate = Opened();
        Assert.False(debate.ShouldEnd(Debate.Longest - TimeSpan.FromSeconds(1)));
        Assert.True(debate.ShouldEnd(Debate.Longest));
    }

    [Fact]
    public void EveryDebateEndsHoweverOftenThePersonCutsIn()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var random = new Random(seed);
            var debate = Opened(seed);
            var steps = 0;

            while (!debate.ShouldEnd(TimeSpan.Zero))
            {
                Assert.True(++steps < 100, "the debate never ends");

                if (random.Next(2) == 0 && debate.WhyNotHear() == null)
                {
                    debate.Hear("Here is a fact.");
                }

                var seat = debate.Next();
                var heard = debate.HeardSince(seat).ToList();
                debate.Take(seat, "A turn.", random.Next(-2, 3), heard.Count > 0 ? heard[random.Next(heard.Count)] : null);
            }

            Assert.True(debate.ArguingSoFar <= Debate.MostArguingTurns);
            Assert.True(debate.Words <= Debate.MostWords);
        }
    }

    [Fact]
    public void ThePersonIsHeardEightTimes()
    {
        var debate = Opened();

        for (var i = 0; i < Debate.MostWords; i++)
        {
            Assert.Null(debate.WhyNotHear());
            debate.Hear("A fact.");
            Speak(debate);
        }

        Assert.NotNull(debate.WhyNotHear());
        Assert.Throws<InvalidOperationException>(() => debate.Hear("One more."));
        Assert.Equal(Debate.MostArguingTurns, debate.Budget);
        debate.Close();
        Assert.NotNull(debate.WhyNotHear());
    }

    [Fact]
    public void TheHeadlineCountsTheTable()
    {
        Assert.Equal("All five are for", Tally.Headline([1, 2, 1, 1, 2]));
        Assert.Equal("All five are against", Tally.Headline([-1, -2, -1, -1, -2]));
        Assert.Equal("The table leans for, 3 to 1, 1 undecided", Tally.Headline([1, 2, 0, -1, 2]));
        Assert.Equal("The table leans against, 3 to 2", Tally.Headline([-1, -2, 1, -1, 2]));
        Assert.Equal("The table is split, 2 to 2, 1 undecided", Tally.Headline([-1, -2, 1, 0, 2]));
        Assert.Equal("All five are undecided", Tally.Headline([0, 0, 0, 0, 0]));
    }
}
