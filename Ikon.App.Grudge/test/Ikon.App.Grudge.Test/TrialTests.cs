/// <summary>The balance of the fight, with computer fighters and fixed seeds. Every number here is a promise to the people who play.</summary>
public class TrialTests
{
    private static Style With(HabitKind kind) => Trial.StyleOf(kind)!;

    public static TheoryData<HabitKind> Kinds => [.. Enum.GetValues<HabitKind>().Where(k => Trial.StyleOf(k) != null)];

    // Few enough fights to be quick, and enough that one fight more or less changes no verdict here
    private const int Fights = 20;

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EveryOrdinaryWayToFightHasAGoodChanceAgainstTheFirstForm(HabitKind kind)
    {
        Assert.InRange(Trial.Run(Plan.First, [With(kind)], Fights).Wins, 0.4, 1);
    }

    [Fact]
    public void ACarelessFighterCanBeatTheFirstFormToo()
    {
        Assert.InRange(Trial.Run(Plan.First, [new Style(0.4)], Fights).Wins, 0.35, 0.9);
    }

    private static Habit HabitOf(HabitKind kind) => Habits.Find([("Mia", Trial.Run(Plan.First, [With(kind)], 6).Tally)]).Single(h => h.Kind == kind);

    [Theory]
    [MemberData(nameof(Kinds))]
    public void TheNextFormAnswersEveryHabit(HabitKind kind)
    {
        var habit = new Habit(kind, "Mia", 11, 12);

        Assert.Contains(Planner.Ready([habit], form: 2).Moves, m => Answers.Fits(m, habit));
    }

    [Fact]
    public void AFormThatIsProvenStillAnswersTheHabitAndIsFair()
    {
        // The habit whose form is proven soonest. The fights are the ones that Prove decided by, so no other computer can count them differently
        const HabitKind Kind = HabitKind.DodgesBack;
        var habit = HabitOf(Kind);
        var plan = Trial.Prove(Planner.Ready([habit], form: 2), [habit]);

        Assert.NotNull(plan);
        Assert.Contains(plan.Moves, m => Answers.Fits(m, habit));
        Assert.InRange(Trial.Run(plan, [With(Kind)], Trial.Fights).Wins, Trial.FewestWinsWithHabit, 1);
        Assert.InRange(Trial.Run(plan, [Style.Ordinary], Trial.Fights).Wins, Trial.FewestWins, 1);
    }

    // The two habits that cost most against the form that answers them
    [Theory]
    [InlineData(HabitKind.HidesBehindPillar)]
    [InlineData(HabitKind.ThrowsFromFar)]
    public void WhoeverGivesUpTheHabitWinsMoreOften(HabitKind kind)
    {
        var plan = Planner.Ready([HabitOf(kind)], form: 2);
        var (kept, changed) = (Trial.Run(plan, [With(kind)], Fights).Wins, Trial.Run(plan, [Style.Ordinary], Fights).Wins);

        Assert.True(changed >= kept + 0.1, $"Keeping the habit wins {kept:0.00} and changing it {changed:0.00}");
    }

    [Fact]
    public void AnUnfairPlanIsMadeEasier()
    {
        // As hard as a plan can be asked for
        var plan = Planner.Ready([], 3) with { Pace = 0.1, Toughness = 9 };
        var fair = Trial.Prove(plan, [])!;

        Assert.InRange(fair.Pace, PlanRules.Fastest, PlanRules.Slowest);
        Assert.InRange(fair.Toughness, PlanRules.Weakest, PlanRules.Toughest);
        // The fights that Prove decided by
        Assert.InRange(Trial.Run(fair, [Style.Ordinary], Trial.Fights).Wins, Trial.FewestWins, 1);
    }

    [Fact]
    public void AFullArenaCanWinToo()
    {
        // One fight may go either way, and the first win is enough
        Assert.Contains(Enumerable.Range(1, 6), seed => Trial.One(Plan.First, [.. Enumerable.Repeat(Style.Ordinary, Fight.Most)], seed).Mode == BossMode.Beaten);
    }
}
