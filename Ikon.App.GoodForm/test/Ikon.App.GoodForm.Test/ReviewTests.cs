/// <summary>What is said about a finished set: the best and the worst rep, what tiredness did, and what to practise.</summary>
public class ReviewTests
{
    public static TheoryData<string> TiringSamples => [.. Samples.All.Where(s => s.IsTiring).Select(s => s.Id)];

    public static TheoryData<string> CleanSamples => [.. Samples.All.Where(s => !s.IsTiring).Select(s => s.Id)];

    private static SetReview ReviewOf(string id)
    {
        var sample = Samples.Find(id)!;
        var played = Sets.Play(sample.Movement, Samples.Frames(sample));
        return Reviewing.Review(sample.Movement, played.Reps, played.Engine.NotCounted, played.Engine.Lost, played.Engine.Held);
    }

    [Theory]
    [MemberData(nameof(TiringSamples))]
    public void A_tiring_sample_shows_its_fault_coming_in(string id)
    {
        var review = ReviewOf(id);
        var isHold = MoveRules.Of(review.Movement).IsHold;

        Assert.NotNull(review.Main);
        var cameIn = Assert.Single(review.Changes, c => c.Kind == ChangeKind.CameIn && c.Fault == review.Main);
        Assert.InRange(cameIn.Rep, 4, 5);
        Assert.Contains(review.Changes, c => c.Kind == ChangeKind.ScoreFell);
        Assert.True(review.Best < cameIn.Rep, $"best {review.Best}");
        Assert.True(review.Worst >= cameIn.Rep, $"worst {review.Worst}");
        Assert.InRange(review.Score, 60, 95);

        if (!isHold)
        {
            Assert.Equal(6, review.Reps.Count);
            Assert.Equal(1, review.NotCounted);
            Assert.Contains(review.Changes, c => c.Kind == ChangeKind.Slower);
        }
    }

    [Theory]
    [MemberData(nameof(CleanSamples))]
    public void A_clean_sample_is_steady_with_nothing_to_fix(string id)
    {
        var review = ReviewOf(id);

        Assert.Null(review.Main);
        Assert.Equal(100, review.Score);
        Assert.Equal([ChangeKind.Steady], review.Changes.Select(c => c.Kind));
        Assert.Equal(0, review.NotCounted);
        Assert.Empty(review.Unjudged);
    }

    [Fact]
    public void Among_equal_reps_the_best_is_the_first_and_the_worst_the_last()
    {
        var review = Reviewing.Review(Movement.Squat, [Sets.Rep(1, 80), Sets.Rep(2, 80), Sets.Rep(3, 80)], 0, 0, 0);

        Assert.Equal((1, 3), (review.Best, review.Worst));
    }

    [Fact]
    public void One_rep_has_no_worst_and_no_set_has_neither()
    {
        Assert.Equal((1, 0), (Reviewing.Review(Movement.Squat, [Sets.Rep(1)], 0, 0, 0).Best, Reviewing.Review(Movement.Squat, [Sets.Rep(1)], 0, 0, 0).Worst));
        Assert.Equal(0, Reviewing.Review(Movement.Squat, [], 2, 0, 0).Best);
    }

    [Fact]
    public void Three_reps_are_too_few_to_say_what_tiredness_did()
    {
        var review = Reviewing.Review(Movement.Squat, [Sets.Rep(1), Sets.Rep(2), Sets.Rep(3, 60, 75, 4, Fault.KneesIn)], 0, 0, 0);

        Assert.Empty(review.Changes);
        Assert.Equal(Fault.KneesIn, review.Main);
    }

    [Fact]
    public void The_fault_to_practise_is_the_one_that_cost_most_over_the_set()
    {
        var spec = MoveRules.Of(Movement.Squat);
        Rep Faulty(int no, params Found[] faults) => Scoring.Rep(spec, no, no * 4, no * 4 + 2, 95, faults, []);

        // Shallow three times costs more than knees in once, though one rep of knees in is worse than one shallow rep
        var review = Reviewing.Review(Movement.Squat, [
            Faulty(1, new Found(Fault.Shallow, 1)), Faulty(2, new Found(Fault.Shallow, 1)), Faulty(3, new Found(Fault.Shallow, 1)), Faulty(4, new Found(Fault.KneesIn, 0.2))], 0, 0, 0);

        Assert.Equal(Fault.Shallow, review.Main);
        Assert.Equal(3, review.MainCount);
        Assert.Equal(4, review.Worst);
    }

    [Fact]
    public void Within_a_rep_the_costliest_fault_comes_first_and_equal_ones_in_the_movements_order()
    {
        var spec = MoveRules.Of(Movement.Squat);

        // Each of these costs 15 points, so the order is the movement's own. A worse lean then comes first
        var rep = Scoring.Rep(spec, 1, 0, 2, 95, [new Found(Fault.Shallow, 1), new Found(Fault.ChestDown, 0.5), new Found(Fault.KneesIn, 0)], []);
        var worse = Scoring.Rep(spec, 1, 0, 2, 95, [new Found(Fault.KneesIn, 0), new Found(Fault.ChestDown, 0.9)], []);

        Assert.Equal([Fault.KneesIn, Fault.ChestDown, Fault.Shallow], rep.Faults.Select(f => f.Fault));
        Assert.Equal(100 - 15 - 15 - 15, rep.Score);
        Assert.Equal(Fault.ChestDown, worse.Faults[0].Fault);
    }

    [Fact]
    public void A_set_that_slows_down_and_gets_shallower_says_both()
    {
        var reps = new[] { Sets.Rep(1), Sets.Rep(2), Sets.Rep(3), Sets.Rep(4), Sets.Rep(5, peak: 86, seconds: 3.6), Sets.Rep(6, peak: 84, seconds: 3.8) };
        var kinds = Reviewing.Review(Movement.Squat, reps, 0, 0, 0).Changes.Select(c => c.Kind).ToList();

        Assert.Equal([ChangeKind.Shallower, ChangeKind.Slower], kinds);
    }
}
