public class ShowTests
{
    [Fact]
    public void AShowNeedsAHerd()
    {
        var show = ShowWith(0);

        Assert.NotNull(show.WhyNotStart());
        show.Start();
        Assert.Equal(Phase.Lobby, show.Phase);
    }

    [Fact]
    public void TheRoundsFollowOneAnotherToTheEnd()
    {
        var show = ShowWith(4);
        show.Start();
        List<Kind> played = [];

        foreach (var kind in Show.Order)
        {
            show.StepTo(Phase.Intro, kind);
            Assert.NotNull(show.WhyNotStart());
            show.StepTo(Phase.Play);
            played.Add(show.Game!.Kind);
            show.StepTo(Phase.Result);
        }

        show.StepTo(Phase.Final);
        Assert.Equal(Show.Order, played);

        // A hall's show waits at the end for its host
        for (var i = 0; i < 60 * Show.Rate; i++)
        {
            show.Step();
        }

        Assert.Equal(Phase.Final, show.Phase);
        Assert.Null(show.WhyNotStart());
    }

    [Fact]
    public void AShowWithoutAHostStartsAgainByItself()
    {
        var show = new Show(3, isLooping: true);
        show.Herd.Join("bot:0", 0, isBot: true, skill: 0.5f);

        show.StepTo(Phase.Final);
        var first = show.Round;
        show.StepTo(Phase.Intro);

        Assert.True(show.Round > first);
        Assert.All(show.Scores, score => Assert.Equal(0, score));
    }

    [Fact]
    public void InputForAnotherRoundIsDropped()
    {
        var show = ShowWith(2);
        show.Start();
        show.StepTo(Phase.Play);
        var animal = show.Person(0);

        show.Hear(animal, show.Round - 1, 80, 0, false, []);
        Assert.Equal(0, animal.Steer);

        show.Hear(animal, show.Round, 80, 0, false, []);
        Assert.Equal(80, animal.Steer);
    }

    [Fact]
    public void NothingCountsBeforeTheRoundIsPlayed()
    {
        var show = ShowWith(2);
        show.Start();
        show.StepTo(Phase.Intro);
        var animal = show.Person(0);

        show.Hear(animal, show.Round, 80, 30, true, []);

        Assert.Equal((0, 0, false), (animal.Steer, animal.Taps, animal.Hold));
    }

    [Fact]
    public void WhatAPageClaimsIsLimited()
    {
        var show = ShowWith(2);
        show.Start();
        show.StepTo(Phase.Play);
        var animal = show.Person(0);

        show.Step();
        show.Hear(animal, show.Round, 500, 1000, false, []);

        // One step has passed, and nobody taps more than Show.MostTaps times a second
        Assert.InRange(animal.Taps, 1, 2);
        Assert.Equal(100, animal.Steer);
    }

    [Fact]
    public void APhoneCountsAtMostThreeTimesInAnySecond()
    {
        var show = ShowWith(2);
        show.Start();
        show.StepTo(Phase.Play);
        var animal = show.Person(0);

        foreach (var steer in new[] { 10, 20, 30, 40 })
        {
            show.Hear(animal, show.Round, steer, 0, false, []);
        }

        Assert.Equal(30, animal.Steer);

        for (var i = 0; i < Show.Rate - 1; i++)
        {
            show.Step();
        }

        // Still within a second of the first of the three. It does not count, but its page is seen
        show.Hear(animal, show.Round, 50, 0, true, []);
        Assert.Equal((30, false, show.Tick), (animal.Steer, animal.Hold, animal.HeardAt));

        // A second after the three, three more count
        show.Step();

        foreach (var steer in new[] { 60, 70, 80, 90 })
        {
            show.Hear(animal, show.Round, steer, 0, false, []);
        }

        Assert.Equal(80, animal.Steer);
    }

    [Fact]
    public void APhoneThatSendsAsOftenAsItsPageDoesLosesNothing()
    {
        var show = ShowWith(2);
        show.Start();
        show.StepTo(Phase.Play);
        var animal = show.Person(0);

        for (var i = 1; i <= 10 * Show.Rate; i++)
        {
            show.Step();

            if (i % Told == 0)
            {
                show.Hear(animal, show.Round, i % 100, 0, false, []);
                Assert.Equal(i % 100, animal.Steer);
            }
        }

        Assert.Equal(0, show.TooMany);
    }

    [Fact]
    public void TwoPagesOfOnePersonPullNoHarderThanOne()
    {
        var show = ShowWith(2);
        show.Start();
        show.StepTo(Phase.Play);
        var animal = show.Person(0);

        // One page has counted ten taps and the other none, and nobody taps any more
        for (var i = 0; i < 6 * Show.Rate; i++)
        {
            show.Step();

            if (i >= Show.Rate && i % Told == 0)
            {
                show.Hear(animal, show.Round, 0, i / Told % 2 == 0 ? 10 : 0, false, []);
            }
        }

        Assert.Equal(10, animal.Taps);
    }

    [Theory]
    [InlineData(Told, 1, 54)]
    [InlineData(1, 1, 1)]
    [InlineData(1, 50, 1)]
    public void HoweverManyMessagesAPageSendsItHasNoMoreTapsThanAFastThumb(int stepsApart, int messagesAtOnce, int atLeast)
    {
        var show = ShowWith(2);
        show.Start();
        show.StepTo(Phase.Play);
        var animal = show.Person(0);
        var claimed = 0;

        for (var i = 0; i < 5 * Show.Rate; i++)
        {
            show.Step();

            for (var m = 0; m < messagesAtOnce && i % stepsApart == 0; m++)
            {
                show.Hear(animal, show.Round, 0, claimed += 100, false, []);
            }
        }

        Assert.InRange(animal.Taps, atLeast, 5 * Show.MostTaps + 1);
    }

    [Fact]
    public void ARoomThatNobodyHasOpenForAMinuteLetsItsHerdGo()
    {
        var show = ShowWith(3, bots: 5);
        show.Herd.Name(show.Person(0), "Mia");
        show.Start();
        show.StepTo(Phase.Result);
        Assert.Contains(show.Scores, score => score > 0);

        Assert.False(show.Idle(Show.EmptyTicks - 1));
        Assert.Equal((8, Phase.Result), (show.Herd.All.Count, show.Phase));

        Assert.True(show.Idle());

        Assert.Equal((0, 0, Phase.Lobby), (show.Herd.All.Count, show.Herd.Here, show.Phase));
        Assert.All(show.Scores, score => Assert.Equal(0, score));
        Assert.Empty(show.News);
        Assert.False(show.Idle(Show.EmptyTicks));
    }

    [Fact]
    public void APageThatLooksInResetsTheMinute()
    {
        var show = ShowWith(3);

        Assert.False(show.Idle(Show.EmptyTicks - 1));
        show.Step();
        Assert.False(show.Idle(Show.EmptyTicks - 1));

        Assert.Equal(3, show.Herd.All.Count);
    }

    [Fact]
    public void AFastThumbKeepsAllItsTaps()
    {
        var show = ShowWith(2);
        show.Start();
        show.StepTo(Phase.Play);
        var animal = show.Person(0);
        var taps = 0;

        // Ten taps a second, told as often as a page tells
        for (var i = 0; i < 15 * Told; i++)
        {
            show.Step();
            taps += i % 2;

            if (i % Told == Told - 1)
            {
                show.Hear(animal, show.Round, 0, taps, false, []);
            }
        }

        Assert.Equal(52, taps);
        Assert.Equal(52, animal.Taps);
    }

    [Fact]
    public void ALostMessageLosesNoTaps()
    {
        var show = ShowWith(2);
        show.Start();
        show.StepTo(Phase.Play);
        var animal = show.Person(0);

        for (var i = 0; i < Show.Rate; i++)
        {
            show.Step();
        }

        show.Hear(animal, show.Round, 0, 4, false, []);

        // The message with 8 never arrives
        for (var i = 0; i < Show.Rate; i++)
        {
            show.Step();
        }

        show.Hear(animal, show.Round, 0, 12, false, []);

        Assert.Equal(12, animal.Taps);
    }

    [Fact]
    public void AHeldPhoneIsLetGoWhenTheRoundEnds()
    {
        var show = ShowWith(8);
        show.Start();
        show.StepTo(Phase.Play, Kind.Muster);

        // Only one person holds, so no team is complete and the round runs out with the finger still down
        show.PlayOut((animal, _) => (0, 0, animal.Place == 0));

        Assert.Equal(Phase.Result, show.Phase);
        Assert.False(show.Person(0).Hold);
    }

    [Fact]
    public void PointsAddUpOverTheRoundsAndAreClearedByANewShow()
    {
        var show = ShowWith(4);
        show.Start();
        show.StepTo(Phase.Play, Kind.Rope);
        show.PlayOut((animal, at) => (0, Teams.SideOf(animal.Team) == 0 ? at / 2 : 0, false));
        var afterRope = show.Scores.ToArray();

        Assert.True(afterRope[0] > afterRope[2]);
        Assert.True(show.Person(0).Points > 0);

        show.StepTo(Phase.Final);
        Assert.All(Enumerable.Range(0, Teams.Count), team => Assert.True(show.Scores[team] >= afterRope[team]));

        show.Start();
        Assert.All(show.Scores, score => Assert.Equal(0, score));
        Assert.All(show.People(), animal => Assert.Equal(0, animal.Points));
    }

    [Fact]
    public void EndingAShowDropsWhatItsPagesStillSend()
    {
        var show = ShowWith(2);
        show.Start();
        show.StepTo(Phase.Play);
        var round = show.Round;

        show.End();
        show.Start();
        show.StepTo(Phase.Play);
        show.Hear(show.Person(0), round, 90, 0, false, []);

        Assert.Equal(0, show.Person(0).Steer);
    }
}
