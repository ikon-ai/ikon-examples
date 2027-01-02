public class MeetingTests
{
    private static readonly Trait[] All = Enum.GetValues<Trait>();

    /// <summary>Every nature a creature can have: three different traits.</summary>
    private static IEnumerable<Trait[]> Natures() =>
        from a in All from b in All where b > a from c in All where c > b select new[] { a, b, c };

    [Fact]
    public void TheSameTwoDoTheSameWhicheverCameFirst()
    {
        foreach (var first in Natures())
        {
            foreach (var second in Natures())
            {
                var (one, other) = (Meeting.Of(first, second), Meeting.Of(second, first));
                Assert.Equal(one.Kind, other.Kind);

                // The same one leads both ways round, unless both could and are as bold as each other
                if (one.Kind != MeetKind.Play && Meeting.Boldness(first) != Meeting.Boldness(second))
                {
                    Assert.NotEqual(one.FirstLeads, other.FirstLeads);
                }
            }
        }
    }

    [Fact]
    public void ATimidCreatureHidesFromAFrighteningOne()
    {
        Assert.Equal(new Meeting(MeetKind.Hide, true), Meeting.Of([Trait.Shy, Trait.Curious, Trait.Sleepy], [Trait.Fierce, Trait.Greedy, Trait.Silly]));
        Assert.Equal(new Meeting(MeetKind.Hide, false), Meeting.Of([Trait.Grumpy, Trait.Greedy, Trait.Silly], [Trait.Shy, Trait.Gentle, Trait.Sleepy]));
    }

    [Fact]
    public void AFierceCreatureChasesWhatDoesNotStandUpToIt()
    {
        Assert.Equal(new Meeting(MeetKind.Chase, false), Meeting.Of([Trait.Playful, Trait.Curious, Trait.Silly], [Trait.Fierce, Trait.Greedy, Trait.Grumpy]));

        // A brave one stands up to it, and so does another fierce one
        Assert.Equal(MeetKind.Play, Meeting.Of([Trait.Brave, Trait.Curious, Trait.Silly], [Trait.Fierce, Trait.Sleepy, Trait.Grumpy]).Kind);
        Assert.Equal(MeetKind.Play, Meeting.Of([Trait.Fierce, Trait.Curious, Trait.Silly], [Trait.Fierce, Trait.Sleepy, Trait.Grumpy]).Kind);
    }

    [Fact]
    public void NobodyIsChasedByACreatureThatIsNotFierce()
    {
        foreach (var first in Natures())
        {
            foreach (var second in Natures())
            {
                var meeting = Meeting.Of(first, second);

                if (meeting.Kind == MeetKind.Chase)
                {
                    Assert.Contains(Trait.Fierce, meeting.FirstLeads ? first : second);
                    Assert.DoesNotContain(Trait.Brave, meeting.FirstLeads ? second : first);
                }

                if (meeting.Kind == MeetKind.Hide)
                {
                    Assert.Contains(Trait.Shy, meeting.FirstLeads ? first : second);
                }
            }
        }
    }

    [Fact]
    public void AGentleCreatureGivesAndAGreedyOneIsGivenTo()
    {
        Assert.Equal(new Meeting(MeetKind.Share, true), Meeting.Of([Trait.Gentle, Trait.Curious, Trait.Sleepy], [Trait.Playful, Trait.Silly, Trait.Brave]));
        Assert.Equal(new Meeting(MeetKind.Share, false), Meeting.Of([Trait.Greedy, Trait.Curious, Trait.Sleepy], [Trait.Playful, Trait.Silly, Trait.Brave]));

        // Two greedy ones give each other nothing
        Assert.Equal(MeetKind.Play, Meeting.Of([Trait.Greedy, Trait.Curious, Trait.Sleepy], [Trait.Greedy, Trait.Silly, Trait.Brave]).Kind);
    }

    [Fact]
    public void EveryKindOfMeetingHappensToSomebody()
    {
        var kinds = Natures().SelectMany(a => Natures().Select(b => Meeting.Of(a, b).Kind)).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());

        // 14400 pairs. No kind is rarer than one meeting in twelve, or a meadow would show only one thing
        Assert.All(Enum.GetValues<MeetKind>(), kind => Assert.InRange(kinds.GetValueOrDefault(kind), 1200, 14400));
    }
}

public class MeadowTests
{
    private static Dweller Walker(string id, params Trait[] traits) => new(id, Gait.Walk, traits.Length > 0 ? traits : [Trait.Curious, Trait.Silly, Trait.Brave]);

    private static Meadow Full(int seed, out List<Dweller> dwellers)
    {
        var random = new Random(seed);
        var meadow = new Meadow(seed);
        dwellers = [.. Enumerable.Range(0, Meadow.Most).Select(i => new Dweller($"b{i:00}", (Gait)(i % 3), [.. Enum.GetValues<Trait>().OrderBy(_ => random.Next()).Take(3)]))];

        foreach (var dweller in dwellers)
        {
            Assert.True(meadow.Add(dweller, 0, isNew: false));
        }

        return meadow;
    }

    [Fact]
    public void AFullMeadowKeepsEverybodyInsideItAndOnlyFliersLeaveTheGround()
    {
        var meadow = Full(11, out var dwellers);
        var gaits = dwellers.ToDictionary(d => d.Id, d => d.Gait);

        for (var now = 0.0; now < 600; now += 0.5)
        {
            meadow.Step(now);

            foreach (var move in meadow.Moves)
            {
                Assert.InRange(move.ToX, Meadow.Left, Meadow.Right);
                Assert.InRange(move.ToY, Meadow.Back, Meadow.Front);
                Assert.InRange(move.Height, 0, 1);
                Assert.True(move.End > move.Start, "a move takes time");

                if (gaits[move.Id] != Gait.Fly)
                {
                    Assert.Equal(0, move.Height);
                }
            }
        }

        Assert.Equal(Meadow.Most, meadow.Moves.Count);
    }

    [Fact]
    public void CreaturesMeetOnlyWhenBothAreFreeAndAreLeftAloneAfterwards()
    {
        var meadow = Full(5, out _);
        var last = new Dictionary<string, double>();
        var kinds = new HashSet<MeetKind>();
        var meetings = 0;

        for (var now = 0.0; now < 900; now += 0.5)
        {
            foreach (var met in meadow.Step(now))
            {
                foreach (var id in new[] { met.Lead, met.Other })
                {
                    // A meeting, and then some time alone, before the next one
                    Assert.True(!last.TryGetValue(id, out var before) || now - before >= Meadow.MeetTime + Meadow.Alone, $"{id} met again after {now - last.GetValueOrDefault(id)} s");
                    last[id] = now;
                }

                Assert.Equal(met.Other, meadow.Moves.Single(m => m.Id == met.Lead).With);
                Assert.Equal(met.Lead, meadow.Moves.Single(m => m.Id == met.Other).With);
                kinds.Add(met.Kind);
                meetings++;
            }
        }

        // With thirty creatures on a fixed seed there are 560 meetings in fifteen minutes. A meadow where nobody ever meets is broken
        Assert.InRange(meetings, 150, 2000);
        Assert.Equal(4, kinds.Count);
    }

    [Fact]
    public void TwoCreaturesThatStandTogetherMeetAndTheTimidOneGoesBehindABush()
    {
        var meadow = new Meadow(1);
        meadow.Add(Walker("shy", Trait.Shy, Trait.Sleepy, Trait.Gentle), 0, isNew: true);
        meadow.Add(Walker("fierce", Trait.Fierce, Trait.Grumpy, Trait.Greedy), 0, isNew: true);

        // Both climb off the sheet in the same place, and nobody meets while doing that
        Assert.Empty(meadow.Step(1));
        var met = Enumerable.Range(0, 400).Select(i => meadow.Step(Meadow.ArriveTime + i * 0.25)).First(m => m.Count > 0).Single();
        var hiding = meadow.Moves.Single(m => m.Id == "shy");

        Assert.Equal(new Met("shy", "fierce", MeetKind.Hide, met.At), met);
        Assert.Equal(Doing.Hide, hiding.Doing);
        Assert.Contains((hiding.ToX, hiding.ToY), Meadow.Hides);
        Assert.Equal(Doing.Seek, meadow.Moves.Single(m => m.Id == "fierce").Doing);
    }

    [Fact]
    public void AMeadowIsTheSameEveryTimeFromTheSameSeed()
    {
        var (one, other) = (Full(3, out _), Full(3, out _));

        for (var now = 0.0; now < 120; now += 0.5)
        {
            Assert.Equal(one.Step(now), other.Step(now));
        }

        Assert.Equal(one.Moves.OrderBy(m => m.Id), other.Moves.OrderBy(m => m.Id));
    }

    [Fact]
    public void AMeadowTakesNoMoreThanTheMostAndNobodyTwice()
    {
        var meadow = Full(2, out _);

        Assert.False(meadow.Add(Walker("late"), 0, isNew: true));
        Assert.True(meadow.Remove("b00"));
        Assert.True(meadow.Add(Walker("late"), 0, isNew: true));
        Assert.False(meadow.Add(Walker("late"), 0, isNew: true));
        Assert.False(meadow.Remove("b00"));
    }

    [Fact]
    public void ATouchedCreatureJumpsWhereItIsUnlessItIsBusy()
    {
        var meadow = new Meadow(4);
        meadow.Add(Walker("a"), 0, isNew: true);

        // Still climbing off its sheet
        Assert.False(meadow.Touch("a", 1));
        meadow.Step(Meadow.ArriveTime);
        var version = meadow.Version;
        var walking = meadow.Moves.Single();
        var at = walking.At(Meadow.ArriveTime + 0.4);

        Assert.True(meadow.Touch("a", Meadow.ArriveTime + 0.4));
        var jump = meadow.Moves.Single();

        Assert.Equal(Doing.Startled, jump.Doing);
        Assert.Equal((at.X, at.Y), (jump.FromX, jump.FromY));
        Assert.Equal((at.X, at.Y), (jump.ToX, jump.ToY));
        Assert.True(meadow.Version > version);
        Assert.False(meadow.Touch("a", Meadow.ArriveTime + 0.5));
        Assert.False(meadow.Touch("nobody", 5));
    }

    [Fact]
    public void WhenACreatureGoesTheOneItWasWithGoesOnAlone()
    {
        var meadow = new Meadow(1);
        meadow.Add(Walker("a", Trait.Playful, Trait.Silly, Trait.Curious), 0, isNew: true);
        meadow.Add(Walker("b", Trait.Playful, Trait.Silly, Trait.Brave), 0, isNew: true);
        _ = Enumerable.Range(0, 400).Select(i => meadow.Step(Meadow.ArriveTime + i * 0.25)).First(m => m.Count > 0);

        Assert.Equal("b", meadow.Moves.Single(m => m.Id == "a").With);
        meadow.Remove("b");
        Assert.Null(meadow.Moves.Single().With);
    }

    [Fact]
    public void ASleepyCreatureIsSlowerAndAPlayfulOneFaster()
    {
        var (sleepy, plain, playful) = (Walker("s", Trait.Sleepy, Trait.Shy, Trait.Gentle), Walker("p"), Walker("f", Trait.Playful, Trait.Shy, Trait.Gentle));

        Assert.True(Meadow.Speed(sleepy) < Meadow.Speed(plain) && Meadow.Speed(plain) < Meadow.Speed(playful));
        Assert.True(Meadow.Speed(plain with { Gait = Gait.Fly }) > Meadow.Speed(plain));
    }
}
