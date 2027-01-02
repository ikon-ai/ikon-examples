/// <summary>What the coach says, and when it keeps quiet.</summary>
public class CoachTests
{
    private static RepDone Done(int no, Fault? fault = null, double severity = 0.4) =>
        new(new Rep(no, no * 4, no * 4 + 2, 95, 80, fault is { } f ? [new Found(f, severity)] : [], []), []);

    [Fact]
    public void One_thing_is_asked_and_then_the_person_gets_a_rep_to_work_on_it()
    {
        var coach = new Coach(Movement.Squat);
        var cues = Enumerable.Range(1, 5).Select(no => coach.On(Done(no, Fault.KneesIn))!).ToList();

        Assert.Equal([CueKind.Fix, CueKind.Count, CueKind.Fix, CueKind.Count, CueKind.Fix], cues.Select(c => c.Kind));
        Assert.All(cues.Where(c => c.Kind == CueKind.Fix), c => Assert.Equal(Fault.KneesIn, c.Fault));
    }

    [Fact]
    public void A_bad_fault_is_said_again_at_once()
    {
        var coach = new Coach(Movement.Squat);
        var cues = Enumerable.Range(1, 3).Select(no => coach.On(Done(no, Fault.KneesIn, Coach.TooBadToWait + 0.1))!).ToList();

        Assert.All(cues, c => Assert.Equal(CueKind.Fix, c.Kind));
    }

    [Fact]
    public void A_clean_rep_after_a_correction_is_praised_and_later_ones_are_counted()
    {
        var coach = new Coach(Movement.Squat);
        coach.On(Done(1, Fault.ChestDown));

        Assert.Equal(CueKind.Fixed, coach.On(Done(2))!.Kind);
        Assert.Equal(new Cue(CueKind.Count, Number: 3), coach.On(Done(3)));
    }

    [Fact]
    public void Another_fault_is_said_without_waiting()
    {
        var coach = new Coach(Movement.Squat);
        coach.On(Done(1, Fault.ChestDown));

        Assert.Equal(new Cue(CueKind.Fix, Fault.KneesIn, 2), coach.On(Done(2, Fault.KneesIn)));
    }

    [Fact]
    public void Only_the_fault_that_matters_most_is_said()
    {
        var spec = MoveRules.Of(Movement.Squat);
        var rep = Scoring.Rep(spec, 1, 0, 2, 75, [new Found(Fault.Shallow, 0.9), new Found(Fault.KneesIn, 0.3)], []);

        Assert.Equal(Fault.KneesIn, new Coach(Movement.Squat).On(new RepDone(rep, []))!.Fault);
    }

    [Fact]
    public void Every_try_that_did_not_count_and_every_lost_rep_is_told()
    {
        var coach = new Coach(Movement.PushUp);

        Assert.Equal(CueKind.NotCounted, coach.On(new NotCounted(50))!.Kind);
        Assert.Equal(CueKind.NotCounted, coach.On(new NotCounted(50))!.Kind);
        Assert.Equal(CueKind.Lost, coach.On(new LostRep())!.Kind);
        Assert.Equal(CueKind.Hidden, coach.On(new WentHidden())!.Kind);
    }

    [Fact]
    public void A_hold_is_told_its_seconds()
    {
        var coach = new Coach(Movement.Plank);

        Assert.Equal(CueKind.HoldStart, coach.On(new HoldBegan())!.Kind);
        Assert.Equal(new Cue(CueKind.HoldTime, Number: 5), coach.On(Piece(1, 0, 5)));
        Assert.Equal(new Cue(CueKind.Fix, Fault.HipsSag, 10), coach.On(Piece(2, 5, 5, Fault.HipsSag)));

        // The last piece ends when the person gets up, and is told as long as it was
        Assert.Equal(new Cue(CueKind.Fixed, Number: 13), coach.On(Piece(3, 10, 3.2)));
    }

    private static RepDone Piece(int no, double start, double seconds, Fault? fault = null) =>
        new(new Rep(no, start, start + seconds, 0, 80, fault is { } f ? [new Found(f, 0.4)] : [], []), []);

    [Fact]
    public void The_whole_tiring_squat_gets_few_words()
    {
        var sample = Samples.Find("squat-tiring")!;
        var coach = new Coach(sample.Movement);
        var cues = Sets.Play(sample.Movement, Samples.Frames(sample)).Events.Select(coach.On).OfType<Cue>().Select(c => c.Kind).ToList();

        Assert.Equal([CueKind.Ready, CueKind.Count, CueKind.Count, CueKind.Count, CueKind.Fix, CueKind.Fix, CueKind.Fix, CueKind.NotCounted], cues);
    }
}
