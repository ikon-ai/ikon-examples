/// <summary>The plank: timed, judged in pieces of five seconds.</summary>
public class HoldTests
{
    [Fact]
    public void A_clean_hold_is_timed_and_has_no_faults()
    {
        var played = Sets.Play(Movement.Plank, Figure.Hold(22, _ => new RepPlan()));

        // A second passes before the hold counts as begun
        Assert.InRange(played.Engine.Held, 20.5, 21.1);
        Assert.Equal(4, played.Reps.Count);
        Assert.All(played.Reps, r => Assert.Empty(r.Faults));
        Assert.Single(played.Events.OfType<HoldBegan>());
    }

    [Theory]
    [InlineData(Fault.HipsSag)]
    [InlineData(Fault.HipsHigh)]
    public void Hips_out_of_line_are_found_from_when_they_begin(Fault fault)
    {
        var played = Sets.Play(Movement.Plank, Figure.Hold(22, t => t > 11.5 ? Sets.With(fault) : new RepPlan()));

        Assert.Empty(played.Reps[0].Faults);
        Assert.Empty(played.Reps[1].Faults);
        Assert.Equal([fault], played.Reps[2].Faults.Select(f => f.Fault));
        Assert.Equal([fault], played.Reps[3].Faults.Select(f => f.Fault));
    }

    [Fact]
    public void Getting_up_ends_the_hold_and_keeps_its_seconds()
    {
        var plank = Figure.Hold(9, _ => new RepPlan());
        var standing = Figure.Set(Movement.Reach, [], restBefore: 3);
        var frames = plank.Concat(standing.Select(f => f with { T = f.T + 9 })).ToList();
        var played = Sets.Play(Movement.Plank, frames, finish: false);

        var ended = Assert.Single(played.Events.OfType<HoldEnded>());
        Assert.InRange(ended.Held, 7.5, 8.1);

        // One whole piece, and a last one of three seconds, which is long enough to judge
        Assert.Equal(2, played.Reps.Count);
        Assert.InRange(played.Reps[1].Seconds, 2.5, 3.2);

        // The coach says the seconds held, not a full piece for the short one
        var coach = new Coach(Movement.Plank);
        var said = played.Events.Select(coach.On).OfType<Cue>().Where(c => c.Kind == CueKind.HoldTime).Select(c => Lines.For(Movement.Plank, c, null, 0)).ToList();
        Assert.Equal(["Five seconds.", $"{char.ToUpperInvariant(Lines.Number((int)ended.Held)[0])}{Lines.Number((int)ended.Held)[1..]} seconds."], said);
        Assert.InRange((int)ended.Held, 7, 8);
    }

    [Fact]
    public void Somebody_standing_with_their_arms_out_is_not_in_a_plank()
    {
        var reaching = Figure.Set(Movement.Reach, [new RepPlan(Depth: 0.5, Seconds: 8)]);
        var played = Sets.Play(Movement.Plank, reaching);

        Assert.Empty(played.Events.OfType<HoldBegan>());
        Assert.Equal(0, played.Engine.Held);
    }
}
