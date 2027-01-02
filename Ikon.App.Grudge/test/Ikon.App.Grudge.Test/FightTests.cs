public class FightTests
{
    private static Fight Begun(int people, Plan? plan = null)
    {
        var fight = new Fight(plan ?? Plan.First, 7);

        for (var i = 0; i < people; i++)
        {
            fight.Join($"p{i}", $"P{i}");
        }

        fight.Prepare(plan ?? Plan.First);

        fight.Fighters[0].Hands = new Hands(0, 0, Buttons.Throw);
        Until(fight, () => fight.IsOn);

        fight.Fighters[0].Hands = default;
        return fight;
    }

    private static Plan Only(AttackKind kind, Side side = Side.None) => Plan.First with { Moves = [new(kind, Aim.Nearest, side)], Pace = 1 };

    private static void Until(Fight fight, Func<bool> isSo)
    {
        for (var i = 0; !isSo(); i++)
        {
            Assert.True(i < 2000, "It never happened");
            fight.Advance();
        }
    }

    [Fact]
    public void NothingBeginsUntilSomebodyHitsHisHair()
    {
        var fight = new Fight(Plan.First, 1);
        fight.Join("a", "A");
        fight.Prepare(Plan.First);

        for (var i = 0; i < 1200; i++)
        {
            fight.Advance();
        }

        Assert.Equal(BossMode.Preens, fight.Mode);
    }

    [Fact]
    public void NothingBeginsWhileHeSpeaks()
    {
        var fight = new Fight(Plan.First, 1) { IsSpeaking = true };
        var fighter = fight.Join("a", "A")!;
        fight.Prepare(Plan.First);
        fighter.Hands = new Hands(0, 0, Buttons.Throw);
        Until(fight, () => fight.Happenings.Any(h => h.Kind == HappeningKind.Splat));

        Assert.False(fight.IsOn);
        Assert.Equal(fight.MaxHealth, fight.Health);

        fight.IsSpeaking = false;
        Until(fight, () => fight.IsOn);
    }

    [Fact]
    public void WhoStandsStillIsFlungAndIsBackInTwoSeconds()
    {
        var fight = Begun(1, Only(AttackKind.Slap));
        var mia = fight.Fighters[0];
        Until(fight, () => mia.IsDown);
        var at = fight.Step;
        Until(fight, () => !mia.IsDown);

        Assert.InRange(fight.Step - at, 1.9 * Mover.Rate, 2.1 * Mover.Rate);
        Assert.Equal((1, 1), (fight.Falls, mia.Tally.Struck[AttackKind.Slap]));
    }

    [Fact]
    public void ADodgeInTheLastMomentSlipsPastAndFillsTheLeap()
    {
        var fight = Begun(1, Only(AttackKind.Slap));
        var mia = fight.Fighters[0];
        Until(fight, () => fight.Attacks.Count > 0 && fight.Step == fight.Attacks[0].StrikesAt - 4);
        var before = mia.Charge;
        mia.Hands = new Hands(0, 0, Buttons.Dodge);
        fight.Advance();
        mia.Hands = default;

        for (var i = 0; i < 20; i++)
        {
            fight.Advance();
        }

        Assert.False(mia.IsDown);
        Assert.True(mia.Charge > before);
    }

    [Fact]
    public void AFriendWhoIsHelpedUpDoesNotCountAsAFall()
    {
        var fight = Begun(2, Only(AttackKind.Slap));
        var (down, helper) = (fight.Fighters[0], fight.Fighters[1]);
        // Too far apart for one slap
        (helper.Body.X, helper.Body.Z) = (-helper.Body.X, helper.Body.Z);
        Until(fight, () => down.IsDown || helper.IsDown);
        (down, helper) = down.IsDown ? (down, helper) : (helper, down);

        for (var i = 0; down.IsDown; i++)
        {
            Assert.True(i < 2000, "Nobody helped");
            var far = Math.Max(0.1, Mover.Far(down.Body.X - helper.Body.X, down.Body.Z - helper.Body.Z));
            helper.Hands = new Hands((down.Body.X - helper.Body.X) / far, (down.Body.Z - helper.Body.Z) / far, Buttons.None);
            fight.Advance();
        }

        Assert.Equal(0, fight.Falls);
        Assert.Equal(1, helper.Tally.Helps[down.Name]);
    }

    [Fact]
    public void OneBeginnerCannotLoseItForTheOthers()
    {
        var fight = Begun(2, Only(AttackKind.Flop));

        fight.Fighters[1].SafeUntil = int.MaxValue;

        for (var i = 0; fight.Fighters[0].Falls < 5; i++)
        {
            Assert.True(i < 20000, $"{fight.Fighters[0].Falls} falls, he {fight.Mode}");
            // The beginner stands in front of him, and the other one too far away to help
            (fight.Fighters[1].Body.X, fight.Fighters[1].Body.Z) = (-20, 0);

            if (!fight.Fighters[0].IsDown)
            {
                (fight.Fighters[0].Body.X, fight.Fighters[0].Body.Z) = (8, 0);
            }

            fight.Advance();
        }

        Assert.Equal(3, fight.Falls);
    }

    [Fact]
    public void WhatIsThrownFromFarComesBackFromTheMirror()
    {
        var fight = Begun(1, Only(AttackKind.Mirror));
        var mia = fight.Fighters[0];
        Until(fight, () => fight.Attacks.Any(a => a.Kind == AttackKind.Mirror && fight.Step > a.StrikesAt));
        var health = fight.Health;
        mia.Hands = new Hands(0, 0, Buttons.Throw);
        Until(fight, () => fight.Attacks.Any(a => a.Kind == AttackKind.Return));

        Assert.Equal(health, fight.Health);
    }

    [Fact]
    public void APillarHidesFromTheSprayButNotFromPerfume()
    {
        var pillar = Mover.Pillars[0];
        var spray = new Attack { Id = 1, Kind = AttackKind.Spray, Side = Side.Left, Start = 0, Warn = 0 };
        var cloud = new Attack { Id = 2, Kind = AttackKind.Perfume, Start = 0, Warn = 0, X = pillar.X, Z = pillar.Z + 3 };
        bool IsHit(Attack a, int pillars) => Enumerable.Range(0, Kit.SpraySteps).Any(t => Kit.Strikes(a, t, pillar.X, 0, pillar.Z + 3, pillars));

        Assert.False(IsHit(spray, pillars: 7));
        Assert.True(IsHit(spray, pillars: 6));
        Assert.True(IsHit(cloud, pillars: 7));
    }

    [Fact]
    public void ASecondPersonMakesHimBiggerButNotHealthier()
    {
        var fight = Begun(1);
        fight.Fighters[0].Hands = new Hands(0, 0, Buttons.Throw);
        Until(fight, () => fight.Health < fight.MaxHealth * 0.9);
        var (share, most) = (fight.Health / fight.MaxHealth, fight.MaxHealth);
        fight.Join("late", "Late");

        Assert.Equal(share, fight.Health / fight.MaxHealth, 6);
        Assert.Equal(most * 2, fight.MaxHealth, 0);
    }

    [Fact]
    public void SomebodyWhoIsAwayIsLeftAlone()
    {
        var fight = Begun(2, Only(AttackKind.Slap));
        fight.SetAway(fight.Fighters[0], true);
        Until(fight, () => fight.Fighters[1].IsDown);

        Assert.Equal(0, fight.Fighters[0].Tally.Strikes);
        Assert.Equal(Fight.FallsFor(1), fight.MostFalls);
    }

    [Fact]
    public void ASeventeenthPersonFindsTheArenaFull()
    {
        var fight = Begun(16);

        Assert.Null(fight.Join("x", "X"));
        Assert.Equal(16, fight.Fighters.Select(f => f.Seat).Distinct().Count());
    }

    [Fact]
    public void ACrowdStillFitsInOneMessage()
    {
        var fight = Begun(Fight.Most);
        var (longest, attacks, thrown) = (0, 0, 0);

        for (var i = 0; i < 600; i++)
        {
            foreach (var fighter in fight.Fighters)
            {
                fighter.Hands = new Hands(0, 0, Buttons.Throw);
            }

            fight.Advance();
            longest = Math.Max(longest, Snapshot.Write(fight, _ => 0).Length);
            (attacks, thrown) = (Math.Max(attacks, fight.Attacks.Count), Math.Max(thrown, fight.InTheAir.Count));
        }

        // Without a full arena in the message its length says nothing
        Assert.True(attacks > 0 && thrown >= Fight.Most, $"{attacks} attacks and {thrown} things in the air");
        Assert.InRange(longest, 100, 1000);
    }
}

public class ReinsTests
{
    private static byte[] Inputs(params (sbyte X, sbyte Z, byte Buttons)[] steps) => [.. steps.SelectMany(s => new[] { (byte)s.X, (byte)s.Z, s.Buttons })];

    [Fact]
    public void ALostMessageIsMadeUpForByTheNext()
    {
        var reins = new Reins();
        reins.Hear(12, Inputs((50, 0, 0), (0, 0, 1), (0, 100, 2)), now: 9);

        Assert.Equal(0.5, reins.Take(10).X);
        Assert.True(reins.Take(11).Has(Buttons.Dodge));
        Assert.Equal((1.0, Buttons.Throw), (reins.Take(12).Z, reins.Take(12).Buttons));
    }

    [Fact]
    public void WhenNothingComesTheFighterStopsAndLaterCountsAsAway()
    {
        var reins = new Reins();
        reins.Come(0);
        reins.Hear(1, Inputs((100, 0, 0)), now: 0);

        Assert.Equal(1, reins.Take(1).X);
        Assert.Equal(0, reins.Take(200).X);
        Assert.False(reins.IsAway(Reins.AwayAfter));
        Assert.True(reins.IsAway(Reins.AwayAfter + 2));
    }

    [Fact]
    public void NonsenseIsNotObeyed()
    {
        var reins = new Reins();
        reins.Hear(9000, Inputs((100, 0, 0)), now: 5);
        reins.Hear(6, [1, 2], now: 5);
        reins.Hear(6, Inputs((-128, 0, 255)), now: 5);

        Assert.Equal((-1.0, 7), (reins.Take(6).X, (int)reins.Take(6).Buttons));
        Assert.Equal(default, reins.Take(9000));
        Assert.InRange(reins.Early, (sbyte)0, (sbyte)1);
    }
}
