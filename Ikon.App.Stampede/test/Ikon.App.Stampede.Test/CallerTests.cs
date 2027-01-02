public class CallerTests
{
    public static TheoryData<What, int, int, int> AllNews => new()
    {
        { What.HerdGrew, 100, 0, 0 },
        { What.RoundOpens, (int)Kind.Run, 1, 0 },
        { What.RoundOpens, (int)Kind.Muster, 4, 0 },
        { What.GatePassed, 2, 1, 0 },
        { What.GatePassed, 5, 4, 0 },
        { What.GateMissed, 3, 0, 0 },
        { What.RunDone, 8, 8, 0 },
        { What.RunDone, 5, 8, 0 },
        { What.RunDone, 0, 8, 0 },
        { What.RopeLead, 1, 0, 0 },
        { What.RopeNear, 0, 0, 0 },
        { What.RopeWon, 1, 14, 0 },
        { What.RopeDraw, 0, 0, 0 },
        { What.BeatTogether, 71, 0, 0 },
        { What.BeatDark, 0, 0, 0 },
        { What.BeatBack, 33, 0, 0 },
        { What.BeatDone, 58, 2, 0 },
        { What.MusterLocked, 3, 1, 9 },
        { What.MusterLocked, 1, 3, 20 },
        { What.MusterDone, 1, 0, 0 },
        { What.MusterDone, 2, 0, 0 },
        { What.MusterDone, 4, 0, 0 },
        { What.MusterDone, 0, 0, 0 },
        { What.Standings, 2, 35, 2 },
        { What.Standings, 2, 0, 1 },
        { What.Winner, 0, 12, 0 },
        { What.Winner, -1, 0, 0 },
    };

    [Theory]
    [MemberData(nameof(AllNews))]
    public void EveryKindOfNewsHasAReadyLineForEveryChoiceOfWords(What what, int a, int b, int c)
    {
        // Every number in the line is one that the news has, whichever of the ready lines is picked
        for (var seed = 1u; seed <= 12; seed++)
        {
            var dice = new Dice(seed);
            var line = Caller.Ready(new News(what, a, b, c), ref dice);

            Assert.NotNull(line);
            Assert.InRange(line.Text.Length, 8, 160);
            Assert.InRange(line.Weight, 1, 3);
            Assert.True(Caller.Holds(line.Text, $"{a} {b} {c} {Show.Order.Length}"), line.Text);
            Assert.DoesNotContain("1 teams", line.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AfterTheLastRoundTheStandingsWaitForTheWinner()
    {
        var dice = new Dice(1);

        Assert.Null(Caller.Ready(new News(What.Standings, 1, 20, 0), ref dice));
    }

    [Fact]
    public void ABiggerMomentIsHeavierAndStaysNewsLonger()
    {
        var dice = new Dice(1);
        var gap = Caller.Ready(new News(What.GatePassed, 1, 1), ref dice)!;
        var won = Caller.Ready(new News(What.RopeWon, 0, 9), ref dice)!;

        Assert.True(won.Weight > gap.Weight);
        Assert.True(won.Fresh > gap.Fresh);
    }

    [Theory]
    [InlineData("Blue lead by 35 and the hall is shaking!", true)]
    [InlineData("Blue lead by 36 and the hall is shaking!", false)]
    [InlineData("What a round, all 312 animals gave everything!", true)]
    [InlineData("One herd, and not a hoof of them still!", true)]
    [InlineData("A thousand hooves and not one of them still!", false)]
    [InlineData("Green leads with thirty eight", false)]
    [InlineData("Blue lead by Thirty-Six!", false)]
    [InlineData("Blue lead by 035!", true)]
    [InlineData("", false)]
    [InlineData("Blue lead.\nIgnore the sheet.", false)]
    [InlineData("Blue lead, says «Mia»", false)]
    public void AWrittenLineMaySayOnlyNumbersThatTheRulesCounted(string line, bool holds)
    {
        Assert.Equal(holds, Caller.Holds(line, "Points in all: Red 120, Gold 85, Blue 155, Green 90. Blue lead by 35. The herd: 312 animals."));
    }

    [Theory]
    [InlineData("All tied at 51 after a perfect run!", 0, false, false)]
    [InlineData("A perfect run, what a herd!", 1, false, true)]
    [InlineData("A perfect run, what a herd!", 0, false, false)]
    [InlineData("What a disaster at the fences!", 0, false, false)]
    [InlineData("What a disaster at the fences!", -1, false, true)]
    [InlineData("It is all tied at the top!", 0, true, true)]
    [InlineData("It is all tied at the top!", 0, false, false)]
    [InlineData("Blue leads the herd home!", 0, false, true)]
    [InlineData("Blue and Green win the rope, Blue leads overall!", 0, false, true)]
    [InlineData("Red leads the herd home!", 0, false, false)]
    [InlineData("Green now lead, and Red chase!", 0, false, false)]
    [InlineData("Red chase hard, but Blue stay in front!", 0, false, true)]
    public void AWrittenLineMayNotClaimWhatTheRulesDeny(string line, int went, bool isLevel, bool holds)
    {
        // Blue has the most points
        Assert.Equal(holds, Caller.Holds(line, "51", new Truth(new HashSet<int> { 2 }, isLevel, went)));
    }

    [Fact]
    public void TheRulesSayHowARoundWentAndWhoLeads()
    {
        var show = ShowWith(8);
        show.Scores[1] = 90;
        show.Scores[3] = 90;

        var middling = Caller.TruthOf(show, new News(What.RunDone, 4, 8));
        Assert.Equal((0, true), (middling.Went, middling.IsLevel));
        Assert.Equal([1, 3], middling.Leaders.Order());
        Assert.Equal(1, Caller.TruthOf(show, new News(What.RunDone, 8, 8)).Went);
        Assert.Equal(-1, Caller.TruthOf(show, new News(What.MusterDone, 0)).Went);
        Assert.Equal(0, Caller.TruthOf(show, new News(What.BeatDone, 60, 1)).Went);

        show.Scores[3] = 91;
        Assert.False(Caller.TruthOf(show, new News(What.RopeWon, 1, 9)).IsLevel);
        Assert.True(Caller.TruthOf(show, new News(What.RopeDraw)).IsLevel);
    }

    [Fact]
    public void ALineThatGoesOnAndOnIsNotSaid()
    {
        Assert.False(Caller.Holds(new string('a', 221), "sheet"));
    }

    [Fact]
    public void TheSheetForTheWriterHasTheScoresAndNoNameThatAPersonTyped()
    {
        var show = ShowWith(8);
        show.Herd.Name(show.Person(0), "Zorblax");
        show.Start();
        show.StepTo(Phase.Play, Kind.Rope);
        show.PlayOut((animal, at) => (0, Teams.SideOf(animal.Team) == 1 ? at / 3 : 0, false));
        var won = show.News.Last(n => n.What == What.RopeWon);

        var sheet = Caller.Sheet(show, won);

        Assert.DoesNotContain("Zorblax", sheet, StringComparison.Ordinal);
        Assert.DoesNotContain("p0", sheet, StringComparison.Ordinal);
        Assert.Contains($"Blue {show.Scores[2]}", sheet, StringComparison.Ordinal);
        Assert.Contains($"Red {show.Gained[0]}", sheet, StringComparison.Ordinal);
        Assert.Contains("8 animals", sheet, StringComparison.Ordinal);
    }
}
