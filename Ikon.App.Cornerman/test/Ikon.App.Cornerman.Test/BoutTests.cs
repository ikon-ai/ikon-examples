public class BoutTests
{
    private static Bout InFight(string blue = "hippo", int seed = 1, Career? career = null)
    {
        var bout = new Bout(new Wrestler(Cast.Of(blue), career ?? Career.New), new Wrestler(Cast.Of("frog"), Career.New), new Random(seed));

        while (bout.Phase == Phase.Entrance)
        {
            bout.Step();
        }

        return bout;
    }

    private static List<Event> Run(Bout bout, double seconds)
    {
        var events = new List<Event>();

        for (var until = bout.Time + seconds; bout.Time < until;)
        {
            events.AddRange(bout.Step());
        }

        return events;
    }

    private static readonly Career Trusting = Career.New with { Trust = 0.98 };

    [Fact]
    public void A_fighter_moves_in_the_step_in_which_it_hears_the_word()
    {
        var bout = InFight(career: Trusting);

        Assert.Equal(Heard.Obeyed, bout.MindOf(0).Hear(bout, 0, Command.Duck, 0.5, []));
        Assert.Equal(Move.Duck, bout.Fighters[0].Move);
        Assert.Equal(Move.Stand, bout.Fighters[1].Move);
    }

    [Theory]
    [InlineData(Move.Pie, Command.Duck, true)]
    [InlineData(Move.Roll, Command.Jump, true)]
    [InlineData(Move.Belly, Command.Dodge, true)]
    [InlineData(Move.Grab, Command.Dodge, true)]
    [InlineData(Move.Pie, Command.Jump, false)]
    [InlineData(Move.Roll, Command.Duck, false)]
    [InlineData(Move.Belly, Command.Duck, false)]
    public void The_right_word_a_second_after_the_first_sign_saves_the_fighter(Move attack, Command word, bool isSaved)
    {
        var bout = InFight(career: Trusting);
        Assert.True(bout.Start(1, attack, Command.Now));
        Run(bout, 1);
        bout.MindOf(0).Hear(bout, 0, word, 0, []);
        var events = Run(bout, 1.6);

        Assert.Equal(isSaved, events.Any(e => e is { What: Happened.Evaded, Who: 0 }));
        Assert.Equal(!isSaved, events.Any(e => e is { What: Happened.Hit or Happened.Splat, Who: 1 }));
    }

    [Fact]
    public void A_defence_that_was_told_early_holds_until_the_blow()
    {
        var bout = InFight(career: Trusting);
        bout.Start(1, Move.Pie, Command.Now);
        Run(bout, 0.2);
        bout.MindOf(0).Hear(bout, 0, Command.Duck, 0, []);

        Assert.Contains(Run(bout, 2.2), e => e is { What: Happened.Evaded, Who: 0 });
    }

    [Fact]
    public void The_world_slows_down_only_while_a_coach_speaks_and_a_blow_is_near()
    {
        double Slowest(double speaks, double from, double to)
        {
            var bout = InFight(seed: 3);
            var began = bout.Time;
            bout.Start(1, Move.Belly, Command.Now);
            bout.Speaks(0, speaks);
            var slowest = 1.0;

            while (bout.Time < began + to)
            {
                bout.Step();
                slowest = bout.Time > began + from ? Math.Min(slowest, bout.Pace) : slowest;
            }

            return slowest;
        }

        Assert.Equal(1, Slowest(speaks: 1, from: 0, to: 0.9));
        Assert.True(Slowest(speaks: 1, from: 0.9, to: 1.4) < 0.5);
        Assert.Equal(1, Slowest(speaks: 0, from: 0, to: 1.4));
    }

    [Fact]
    public void Holding_the_button_for_ever_does_not_stop_the_blow()
    {
        var bout = InFight(seed: 3);
        bout.Start(1, Move.Belly, Command.Now);
        bout.Speaks(0, 99);
        var steps = 0;

        for (; steps < 200 && !bout.Fighters[1].IsSpent; steps++)
        {
            bout.Step();
        }

        Assert.True(steps * Bout.StepSeconds < 3);
    }

    [Fact]
    public void A_mean_word_makes_the_fighter_sulk_and_a_kind_one_ends_it_sooner()
    {
        var bout = InFight(career: Trusting);
        var mind = bout.MindOf(0);

        Assert.Equal(Heard.Sulking, mind.Hear(bout, 0, Command.Insult, 0, []));
        Assert.True(bout.Fighters[0].Trust < 0.98);
        Assert.Equal(Heard.Sulking, mind.Hear(bout, 0, Command.Duck, 0, []));

        mind.Hear(bout, 0, Command.Praise, 0, []);
        Run(bout, 1.2);
        Assert.NotEqual(Heard.Sulking, mind.Hear(bout, 0, Command.Duck, 0, []));
    }

    [Fact]
    public void Too_many_words_at_once_are_only_noise()
    {
        int Muddled(double pause) => Enumerable.Range(0, 12).Sum(seed =>
        {
            var bout = InFight(seed: seed, career: Trusting);
            var count = 0;

            for (var i = 0; i < 8; i++)
            {
                count += bout.MindOf(0).Hear(bout, 0, Command.Brace, 0, []) == Heard.Muddled ? 1 : 0;
                Run(bout, pause);
            }

            return count;
        });

        // 3.4 of 8 words are lost on average, with a deviation of 0.8
        Assert.True(Muddled(0.3) > 25);
        Assert.Equal(0, Muddled(2));
    }

    [Fact]
    public void A_fighter_who_trusts_the_coach_refuses_less()
    {
        int Refused(double trust) => Enumerable.Range(0, 250).Count(seed =>
        {
            var bout = InFight("yak", seed, Career.New with { Trust = trust });
            return bout.MindOf(0).Hear(bout, 0, Command.Dodge, 0, []) == Heard.Refused;
        });

        // 13 % against 2 %
        Assert.True(Refused(0.2) > Refused(0.9));
    }

    [Fact]
    public void Screaming_calm_down_makes_it_worse()
    {
        var bout = InFight();
        bout.Fighters[0].Nerve = 50;
        bout.MindOf(0).Hear(bout, 0, Command.Calm, 1, []);
        Assert.True(bout.Fighters[0].Nerve < 50);

        bout.MindOf(0).Hear(bout, 0, Command.Calm, 0, []);
        Assert.True(bout.Fighters[0].Nerve > 50);
    }

    [Fact]
    public void Wait_and_now_together_hit_harder_and_sooner()
    {
        var bout = InFight(career: Trusting);
        bout.MindOf(0).Hear(bout, 0, Command.Wait, 0, []);
        Run(bout, 1.5);
        Assert.Equal(Move.Coil, bout.Fighters[0].Move);
        bout.MindOf(0).Hear(bout, 0, Command.Now, 0, []);

        Assert.True(Moves.IsAttack(bout.Fighters[0].Move));
        Assert.True(bout.Fighters[0].Force > 1.2);
        Assert.True(bout.Fighters[0].Windup < Moves.Of(bout.Fighters[0].Move).Windup * 0.6);
    }

    [Fact]
    public void Who_wins_two_rounds_wins_the_bout_with_a_break_after_each_round()
    {
        var events = new List<Event>();
        var bout = Stands.Play(Stands.Beginner, 0.5, new Random(5), see: events.Add);

        Assert.Equal(Phase.Over, bout.Phase);
        Assert.Equal(Bout.RoundsToWin, bout.Rounds[bout.Winner]);
        Assert.True(bout.Rounds[1 - bout.Winner] < Bout.RoundsToWin);
        Assert.Equal(bout.Rounds.Sum(), events.Count(e => e.What == Happened.RoundEnd));
        Assert.Single(events, e => e.What == Happened.BoutEnd);
    }

    [Fact]
    public void The_break_lasts_twenty_seconds_and_waits_for_a_talking_coach_until_the_bell_is_rung()
    {
        double Break(Action<Bout> then, bool isTalking = false)
        {
            var bout = InFight();
            bout.Fighters[1].Balance = 1;

            while (bout.Phase != Phase.Corner)
            {
                bout.Step();
            }

            var began = bout.Time;
            then(bout);

            while (bout.Phase == Phase.Corner)
            {
                if (isTalking && bout.Time - began < 30)
                {
                    bout.Extend(4);
                }

                bout.Step();
            }

            return bout.Time - began;
        }

        Assert.InRange(Break(_ => { }), 19.9, 20.1);
        Assert.InRange(Break(b => b.Skip()), 0.4, 0.6);
        Assert.InRange(Break(_ => { }, isTalking: true), 33, 35);
        Assert.InRange(Break(b => b.Skip(), isTalking: true), 0.4, 0.6);
        Assert.InRange(Break(b => b.Extend(1000)), Bout.LongestCorner - 0.1, Bout.LongestCorner + 0.1);
    }

    [Fact]
    public void A_fighter_who_was_told_to_get_behind_does_it_far_more()
    {
        int Circles(Tactic? agreed) => Enumerable.Range(0, 16).Sum(seed =>
        {
            var bout = InFight(seed: seed);

            if (agreed is { } tactic)
            {
                bout.MindOf(0).Adopt(tactic, double.MaxValue);
            }

            var count = 0;

            while (bout.Phase == Phase.Fight)
            {
                count += bout.Step().Count(e => e is { What: Happened.Moved, Who: 0, Move: Move.Circle });
            }

            return count;
        });

        // 3.4 times in a round against 0.4
        Assert.True(Circles(Tactic.GetBehind) > Circles(null) * 2);
    }

    [Fact]
    public void A_third_thing_makes_the_fighter_forget_the_first()
    {
        var mind = new Mind(new Random(1));
        mind.Adopt(Tactic.GetBehind, 10);
        mind.Adopt(Tactic.UsePies, 10);
        mind.Adopt(Tactic.WatchRoll, 5);

        Assert.Equal([Tactic.UsePies, Tactic.WatchRoll], mind.Plan(0));
        Assert.Equal([Tactic.UsePies], mind.Plan(6));
    }

    [Fact]
    public void Running_along_the_ropes_is_one_touch()
    {
        var touches = new List<(int Who, double Time)>();
        var bout = InFight();
        bout.MindOf(0).Adopt(Tactic.GetBehind, double.MaxValue);
        bout.MindOf(1).Adopt(Tactic.GetBehind, double.MaxValue);
        touches.AddRange(Run(bout, 50).Where(e => e.What == Happened.Ropes).Select(e => (e.Who, e.Time)));

        Assert.NotEmpty(touches);
        Assert.All(touches.GroupBy(t => t.Who), own => Assert.DoesNotContain(own.Zip(own.Skip(1), (a, b) => b.Time - a.Time), gap => gap < 0.4));
    }
}
