public class RunTests
{
    private static Run RunOf(Show show) => Assert.IsType<Run>(show.Game);

    /// <summary>
    /// Steers the way the next gap is, and less hard the nearer it is, as a thumb does. The herd hears of it a third of a second later, so a
    /// hall that pushed as hard as it goes until the herd is there would run past the gap.
    /// </summary>
    private static int Toward(Run run) => run.Next >= Run.Gates ? 0 : (int)Math.Clamp(400 * (run.Course[run.Next].Center - run.X), -100, 100);

    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    [InlineData(99u)]
    public void AHerdThatSteersTogetherGetsThroughEveryGap(uint seed)
    {
        var show = ShowWith(20, seed: seed);
        show.Start();
        show.StepTo(Phase.Play);
        var run = RunOf(show);

        show.PlayOut((_, _) => (Toward(run), 0, false));

        Assert.Equal(Run.Gates, run.Passed);
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    [InlineData(99u)]
    public void AHerdThatSteersTheWrongWayHitsEveryFence(uint seed)
    {
        var show = ShowWith(20, seed: seed);
        show.Start();
        show.StepTo(Phase.Play);
        var run = RunOf(show);

        // Away from the gap, and when it is right ahead, to the nearer edge
        show.PlayOut((_, _) => (Toward(run) is var to and not 0 ? -to : run.X >= 0 ? 100 : -100, 0, false));

        Assert.Equal(0, run.Passed);
    }

    [Fact]
    public void TheHerdGoesWhereMostOfTheHallSteers()
    {
        var show = ShowWith(20);
        show.Start();
        show.StepTo(Phase.Play);
        var run = RunOf(show);

        // 13 of 20 push down, the rest push up
        for (var i = 0; i < Show.Rate; i++)
        {
            foreach (var animal in show.People())
            {
                show.Hear(animal, show.Round, animal.Place < 13 ? 100 : -100, 0, false, []);
            }

            show.Step();
        }

        Assert.Equal(0.3f, run.Mean, 0.001f);
        Assert.True(run.X > 0.1f);
    }

    [Fact]
    public void TwoHalvesThatSteerAgainstEachOtherGoNowhere()
    {
        var show = ShowWith(20);
        show.Start();
        show.StepTo(Phase.Play);
        var run = RunOf(show);

        for (var i = 0; i < 2 * Show.Rate; i++)
        {
            foreach (var animal in show.People())
            {
                show.Hear(animal, show.Round, animal.Place % 2 == 0 ? 100 : -100, 0, false, []);
            }

            show.Step();
        }

        Assert.Equal(0f, run.X, 0.001f);
    }

    [Fact]
    public void TheHerdStaysOnTheField()
    {
        var show = ShowWith(4);
        show.Start();
        show.StepTo(Phase.Play);
        var run = RunOf(show);

        show.PlayOut((_, _) => (100, 0, false));

        Assert.Equal(1f, run.X);
    }

    [Theory]
    [InlineData(100, 0.5f, true)]
    [InlineData(-100, 0.5f, false)]
    [InlineData(10, 0.5f, false)]
    [InlineData(-60, -0.5f, true)]
    [InlineData(0, 0.05f, true)]
    [InlineData(100, 0.05f, false)]
    public void SteeringHelpsWhenItPointsAtTheGapOrRestsInFrontOfIt(int steer, float need, bool helps)
    {
        Assert.Equal(helps, Run.Helps(steer, need, half: 0.3f));
    }

    [Fact]
    public void ATeamThatSteeredRightGetsMoreThanATeamThatDidNot()
    {
        var show = ShowWith(40);
        show.Start();
        show.StepTo(Phase.Play);
        var run = RunOf(show);

        // Three teams steer for the gap, and Green always steers down
        show.PlayOut((animal, _) => (animal.Team == 3 ? 100 : Toward(run), 0, false));

        Assert.True(run.Passed >= 6, $"{run.Passed} gaps");
        Assert.True(show.Gained[0] > show.Gained[3] + 20, $"{show.Gained[0]} and {show.Gained[3]}");
        Assert.True(show.Person(0).Gained > show.Person(3).Gained);
    }

    [Theory]
    [InlineData(1, 1f)]
    [InlineData(20, 1f)]
    [InlineData(200, 0.4f)]
    [InlineData(600, 0.35f)]
    [InlineData(100000, 0.35f)]
    public void TheGapsAreNarrowerForABiggerHerd(int herd, float share)
    {
        Assert.Equal(share, Run.Narrow(herd), 0.001f);

        var (small, big) = (new Dice(5), new Dice(5));
        Assert.Equal(new Run(ref small, 20).Course[3].Half * share, new Run(ref big, herd).Course[3].Half, 0.0001f);
    }

    [Fact]
    public void AShowOpensTheRunForTheHerdThatIsThere()
    {
        var (room, hall) = (ShowWith(20, seed: 9), ShowWith(300, seed: 9));
        room.Start();
        hall.Start();

        Assert.True(((Run)hall.Game!).Course[0].Half < ((Run)room.Game!).Course[0].Half * 0.5f);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(600)]
    public void EveryCourseMakesTheHerdMove(int herd)
    {
        for (var seed = 1u; seed <= 200; seed++)
        {
            var dice = new Dice(seed);
            var course = new Run(ref dice, herd).Course;

            for (var i = 0; i < Run.Gates; i++)
            {
                // Inside the field with room to the edge, so that leaning on the edge gets nobody through
                Assert.True(Math.Abs(course[i].Center) + course[i].Half < 1f);

                if (i > 0)
                {
                    Assert.True(Math.Abs(course[i].Center - course[i - 1].Center) > course[i].Half, $"seed {seed}, gap {i}");
                }
            }
        }
    }
}

public class RopeTests
{
    private static Rope RopeOf(Show show) => Assert.IsType<Rope>(show.Game);

    private static Show AtTheRope(int people)
    {
        var show = ShowWith(people);
        show.Start();
        show.StepTo(Phase.Play, Kind.Rope);
        return show;
    }

    /// <summary>44 people, of whom all but two of Red and Gold go home: 2 against 22.</summary>
    private static Show Lopsided()
    {
        var show = ShowWith(44);

        foreach (var animal in show.People().Where(a => Teams.SideOf(a.Team) == 0 && a.Place >= 4).ToList())
        {
            show.Herd.Remove(animal.Key);
        }

        Assert.Equal([1, 1, 11, 11], show.Herd.Sizes());
        return show;
    }

    [Fact]
    public void ASmallSideThatTapsAsFastAsABigOneHoldsTheRope()
    {
        var show = Lopsided();
        show.Start();
        show.StepTo(Phase.Play, Kind.Rope);
        var rope = RopeOf(show);

        show.PlayOut((_, at) => (0, at / 4, false));

        Assert.Equal(0f, rope.Knot, 0.001f);
        Assert.Equal(2, rope.Winner);
        Assert.Equal(show.Gained[0], show.Gained[2]);
    }

    [Fact]
    public void TheSideThatTapsFasterPullsTheRopeOverBeforeTheTimeIsUp()
    {
        var show = AtTheRope(8);
        var rope = RopeOf(show);

        show.PlayOut((animal, at) => (0, Teams.SideOf(animal.Team) == 1 ? at / 3 : at / 4, false));

        Assert.Equal(1, rope.Winner);
        Assert.Equal(1f, rope.Knot);
        Assert.Contains(show.News, n => n is { What: What.RopeWon, A: 1 } && n.B < 30);
        Assert.True(show.Gained[2] > show.Gained[0]);
        Assert.True(show.Person(2).Gained > 0);
    }

    [Fact]
    public void APhoneInAPocketDoesNotWeakenItsSide()
    {
        // Of the 22 on the side of Blue and Green, 20 joined and put the phone away
        var show = Lopsided();
        show.Start();

        for (var i = 0; i < 40000 && !(show.Phase == Phase.Play && show.Game is Rope); i++)
        {
            show.Step();
        }

        var rope = RopeOf(show);

        while (show.Phase == Phase.Play)
        {
            foreach (var animal in show.People().Where(a => a.Place < 4))
            {
                show.Hear(animal, show.Round, 0, Teams.SideOf(animal.Team) == 1 ? show.At / 3 : show.At / 4, false, []);
            }

            show.Step();
        }

        Assert.Equal(1, rope.Winner);
    }
}

public class BeatTests
{
    private static Show AtTheBeat(int people, out Beat beat)
    {
        var show = ShowWith(people);
        show.Start();
        show.StepTo(Phase.Play, Kind.Beat);
        beat = Assert.IsType<Beat>(show.Game);
        return show;
    }

    /// <summary>Steps the round to the step of a beat.</summary>
    private static void StepToBeat(Show show, int number)
    {
        while (show.At - 1 < number * Beat.Period)
        {
            show.Tend();
            show.Step();
        }
    }

    [Fact]
    public void ATapNearTheBeatCountsAndOneFarFromItDoesNot()
    {
        var show = AtTheBeat(2, out _);
        StepToBeat(show, 10);

        show.Hear(show.Person(0), show.Round, 0, 0, false, Tap(10, Beat.Window - 2));
        show.Hear(show.Person(1), show.Round, 0, 0, false, Tap(10, Beat.Window + 20));

        Assert.Equal(1, show.Person(0).OnBeats);
        Assert.Equal(0, show.Person(1).OnBeats);
    }

    [Fact]
    public void ABeatCountsOnceForEachAnimal()
    {
        var show = AtTheBeat(2, out _);
        StepToBeat(show, 10);
        var animal = show.Person(0);

        show.Hear(animal, show.Round, 0, 0, false, [.. Tap(10, 10), .. Tap(10, 0)]);
        show.Hear(animal, show.Round, 0, 0, false, Tap(10, -10));
        show.Hear(animal, show.Round, 0, 0, false, Tap(9, 0));

        Assert.Equal(1, animal.OnBeats);
    }

    [Theory]
    [InlineData(14)] // not played yet
    [InlineData(7)] // counted long ago
    [InlineData(2)] // before the beats that count
    public void ATapForABeatThatIsNotOnNowIsDropped(int claimed)
    {
        var show = AtTheBeat(2, out _);
        StepToBeat(show, 10);

        show.Hear(show.Person(0), show.Round, 0, 0, false, Tap(claimed, 0));

        Assert.Equal(0, show.Person(0).OnBeats);
    }

    [Fact]
    public void AHerdThatTapsTogetherIsAtAHundredAndHalfAHerdAtFifty()
    {
        var show = AtTheBeat(8, out var beat);

        while (show.Phase == Phase.Play)
        {
            var now = (show.At - 1) / Beat.Period;

            if ((show.At - 1) % Beat.Period == 0)
            {
                foreach (var animal in show.People().Where(a => a.Team != 3 || a.Place % 8 < 4))
                {
                    // Red, Gold and Blue all tap on the beat, and one of Green's two does
                    show.Hear(animal, show.Round, 0, 0, false, Tap(now, 30));
                }
            }

            show.Tend();
            show.Step();
        }

        Assert.Equal(100, show.Gained[0]);
        Assert.Equal(50, show.Gained[3]);
        Assert.Equal(88, beat.Mean);
        Assert.Equal(Beat.Until - Beat.From, show.Person(0).Gained);
    }

    [Fact]
    public void TheHerdIsToldBeforeTheDrumStopsAndWhenItIsBack()
    {
        var show = AtTheBeat(4, out _);
        List<(What What, int At)> told = [];

        while (show.Phase == Phase.Play)
        {
            show.Tend();
            show.Step();
            told.AddRange(show.News.Select(n => (n.What, show.At - 1)));
            show.News.Clear();
        }

        Assert.True(told.Single(t => t.What == What.BeatDark).At < Beat.DarkFrom * Beat.Period);
        Assert.True(told.Single(t => t.What == What.BeatBack).At >= Beat.DarkUntil * Beat.Period);
    }
}

public class MusterTests
{
    private static Show AtTheMuster(int people, out Muster muster)
    {
        var show = ShowWith(people);
        show.Start();
        show.StepTo(Phase.Play, Kind.Muster);
        muster = Assert.IsType<Muster>(show.Game);
        return show;
    }

    [Fact]
    public void ATeamIsCompleteWhenMostOfItHoldsForTwoSeconds()
    {
        // Ten in each team. Eight Reds hold, six Golds hold
        var show = AtTheMuster(40, out var muster);
        var order = show.People().GroupBy(a => a.Team).ToDictionary(g => g.Key, g => g.Select(a => a.Place).ToList());

        for (var i = 0; i < Muster.Hold + 2; i++)
        {
            foreach (var animal in show.People())
            {
                var rank = order[animal.Team].IndexOf(animal.Place);
                show.Hear(animal, show.Round, 0, 0, animal.Team == 0 ? rank < 8 : animal.Team == 1 && rank < 6, []);
            }

            if (i == Muster.Hold - 2)
            {
                Assert.Equal(0, muster.Place[0]);
            }

            show.Step();
        }

        Assert.Equal(1, muster.Place[0]);
        Assert.Equal(0, muster.Place[1]);
        Assert.Equal(60, muster.Held[1]);
    }

    [Fact]
    public void LettingGoStartsTheTwoSecondsAgain()
    {
        var show = AtTheMuster(4, out var muster);

        // Red holds for a second and a half, lets go for a second, and holds again
        show.PlayOut((animal, at) => (0, 0, animal.Team == 0 && at is < 30 or >= 50));

        Assert.Contains(show.News, n => n is { What: What.MusterLocked, A: 0 } && n.C >= 4);
        Assert.Equal(1, muster.Place[0]);
    }

    [Fact]
    public void TheTeamsAreRankedInTheOrderTheyCameTogether()
    {
        var show = AtTheMuster(8, out var muster);

        // Blue first, then Red, and Gold and Green never
        show.PlayOut((animal, at) => (0, 0, animal.Team == 2 || (animal.Team == 0 && at > 100)));

        Assert.Equal([2, 0, 1, 0], muster.Place);
        Assert.Equal(Muster.Prizes[0], show.Gained[2]);
        Assert.Equal(Muster.Prizes[1], show.Gained[0]);
        Assert.Equal(0, show.Gained[1]);
        Assert.Equal(Phase.Result, show.Phase);
    }

    [Fact]
    public void TheRoundEndsAsSoonAsEveryTeamIsTogether()
    {
        var show = AtTheMuster(8, out var muster);

        show.PlayOut((_, _) => (0, 0, true));

        Assert.Equal(4, muster.Place.Count(p => p > 0));
        Assert.Contains(show.News, n => n is { What: What.MusterDone, A: 4 });
        Assert.True(show.Person(0).Gained >= 20);
    }
}
