public class PlanTests
{
    private static readonly Look Look = new(Hair.Curls, HairColor.Sky, Wears.Bow);
    private static readonly Habit Left = new(HabitKind.DodgesLeft, "Mia", 11, 12);

    [Fact]
    public void APlanThatForgetsTheHabitGetsAnAnswer()
    {
        var plan = PlanRules.Check("the Loud", Look, [new(AttackKind.Comb, Aim.Anyone, Side.None), new(AttackKind.Stomp, Aim.Anyone, Side.None), new(AttackKind.Slap, Aim.Anyone, Side.Right), new(AttackKind.Curlers, Aim.Anyone, Side.None)], [Left]);

        Assert.Contains(new Move(AttackKind.Slap, Aim.Dodger, Side.Left), plan.Moves);
        Assert.Equal([HabitKind.DodgesLeft], plan.Learned);
    }

    [Fact]
    public void NonsenseBecomesAPlanWithinTheRules()
    {
        var wild = Enumerable.Repeat(new Move(AttackKind.Mirror, (Aim)77, Side.Back), 3).Concat(Enumerable.Repeat(new Move(AttackKind.Mirror, Aim.Nearest, Side.Back), 30)).Append(new Move(AttackKind.Return, Aim.Anyone, Side.None)).Append(new Move(AttackKind.Sweep, Aim.Anyone, Side.Stay));
        var plan = PlanRules.Check("the <b>Best</b> thing that has ever been seen", Look, wild, []);

        Assert.InRange(plan.Moves.Count, PlanRules.FewestMoves, PlanRules.MostMoves);
        Assert.Single(plan.Moves, m => m.Kind == AttackKind.Mirror);
        Assert.Contains(plan.Moves, m => m is { Kind: AttackKind.Sweep, Side: Side.Left });
        Assert.DoesNotContain(plan.Moves, m => m.Kind == AttackKind.Return);
        Assert.Equal("the Offended", plan.Title);
    }

    [Fact]
    public void AKeptPlanComesBackTheSame()
    {
        var plan = Planner.Ready([Left], 5);
        var back = Plan.FromJson(plan.ToJson());

        Assert.Equal(plan.Moves, back.Moves);
        Assert.Equal((plan.Title, plan.Look, plan.Learned.Single()), (back.Title, back.Look, back.Learned.Single()));
    }

    [Fact]
    public void WordsMoveHimOneStepAndNeverFar()
    {
        Assert.Equal(1, Temper.After(0, 99));
        Assert.Equal(-Temper.Limit, Temper.After(-Temper.Limit, -1));
    }

    [Fact]
    public void HePromisesOnceAndOnlyToSomebodyWhoFlattersHim()
    {
        Assert.Equal(Deal.None, Temper.Grant(Deal.GentleStart, 0, Deal.None));
        Assert.Equal(Deal.GentleStart, Temper.Grant(Deal.GentleStart, 1, Deal.None));
        Assert.Equal(Deal.None, Temper.Grant(Deal.SparesPillars, 3, Deal.GentleStart));
        Assert.Equal(Deal.None, Temper.Grant((Deal)9, 3, Deal.None));
    }

    [Theory]
    [InlineData("I have grown a second hand", true)]
    [InlineData("I saw you do it 40 times", false)]
    [InlineData("Mia will be sorry", false)]
    [InlineData("", false)]
    public void ABoastMakesNoClaims(string line, bool isFine)
    {
        Assert.Equal(isFine, Words.IsBoast(line, ["Mia"]));
    }

    [Fact]
    public void NamesAreCleanedAndNobodySharesANickname()
    {
        Assert.Equal("Mia Leenan", Words.CleanName("  <Mia>\n  Leena{n} "));
        Assert.Null(Words.CleanName("12345"));

        var names = new List<string>();

        for (var i = 0; i < 30; i++)
        {
            names.Add(Words.Nickname("the same person", names));
        }

        Assert.Equal(30, names.Distinct().Count());
    }
}
