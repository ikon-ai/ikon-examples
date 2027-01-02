/// <summary>The one promise of the game: what the coach says decides more than anything else.</summary>
/// <remarks>
/// A bout goes differently where Math.Sin rounds differently, so every limit is at least four standard deviations from the true rate. Won by
/// blue in 3,000 bouts: good 97 %, beginner 45 %, silent 33 %, bad 18 %, random 11 %, late 2 %. With a fighter who has learnt: silent 79 %, random 22 %.
/// Measure again after a change to Moves, Mind or Bout before touching a limit.
/// </remarks>
public class CoachingTests
{
    private static readonly Career Taught = Career.New with { Lessons = Moves.Threats.ToDictionary(t => t, _ => 0.8) };

    private static readonly Lazy<double> Good = new(() => Stands.Wins(Stands.Good, 24));
    private static readonly Lazy<double> Beginner = new(() => Stands.Wins(Stands.Beginner, 50));
    private static readonly Lazy<double> TaughtAndSilent = new(() => Stands.Wins(Stands.Silent, 40, career: Taught));

    [Fact]
    public void Good_advice_wins_and_bad_advice_loses()
    {
        Assert.InRange(Good.Value, 0.8, 1);
        Assert.InRange(Stands.Wins(Stands.Bad, 24), 0, 0.5);
    }

    [Fact]
    public void A_beginner_does_worse_than_a_good_coach_and_better_than_chance()
    {
        Assert.True(Beginner.Value < Good.Value);
        Assert.True(Beginner.Value > Stands.Wins(Stands.Babbler, 50));
    }

    [Fact]
    public void Shouting_anything_is_worse_than_leaving_a_fighter_who_has_learnt_alone()
    {
        Assert.True(Stands.Wins(Stands.Babbler, 24, career: Taught) < TaughtAndSilent.Value);
    }

    [Fact]
    public void A_word_that_comes_late_is_worth_less()
    {
        Assert.True(Stands.Wins(Stands.Good with { Reaction = 1.9, Opportunist = false }, 12) < Good.Value - 0.25);
    }

    // 59 % against the worst rival and 4 % against the best
    [Fact]
    public void A_better_rival_coach_is_harder_to_beat()
    {
        Assert.True(Stands.Wins(Stands.Beginner, 24, rival: 0) > Stands.Wins(Stands.Beginner, 24, rival: 1) + 0.1);
    }

    // At least 99 % with a good coach, and at most 17 % with a bad one
    [Theory]
    [InlineData("frog")]
    [InlineData("walrus")]
    [InlineData("bird")]
    [InlineData("yak")]
    public void Every_creature_can_win_with_a_good_coach_and_needs_one(string kind)
    {
        Assert.InRange(Stands.Wins(Stands.Good, 8, blue: kind, red: "hippo"), 0.7, 1);
        Assert.InRange(Stands.Wins(Stands.Bad, 16, blue: kind, red: "hippo"), 0, 0.55);
    }

    [Fact]
    public void A_fighter_who_has_learnt_from_the_coach_does_better_alone()
    {
        Assert.True(TaughtAndSilent.Value > Stands.Wins(Stands.Silent, 40));
    }
}
