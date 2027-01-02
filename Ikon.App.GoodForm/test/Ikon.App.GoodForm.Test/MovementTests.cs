/// <summary>For each movement: a clean rep counts, half a rep does not, and each fault is found.</summary>
public class MovementTests
{
    public static TheoryData<Movement> Repeated => [Movement.Squat, Movement.Lunge, Movement.PushUp, Movement.Reach];

    public static TheoryData<Movement, Fault> EveryFault
    {
        get
        {
            var data = new TheoryData<Movement, Fault>();

            foreach (var spec in MoveRules.All.Where(m => !m.IsHold))
            {
                foreach (var check in spec.Checks)
                {
                    data.Add(spec.Movement, check.Fault);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Repeated))]
    public void Clean_reps_count_and_have_no_faults(Movement movement)
    {
        var played = Sets.Play(movement, new RepPlan(), new RepPlan(), new RepPlan());

        Assert.Equal(3, played.Reps.Count);
        Assert.All(played.Reps, r => Assert.Empty(r.Faults));
        Assert.All(played.Reps, r => Assert.Equal(100, r.Score));
        Assert.All(played.Reps, r => Assert.Empty(r.Unjudged));
        Assert.Equal(0, played.Engine.NotCounted);
        Assert.Equal([1, 2, 3], played.Reps.Select(r => r.No));
    }

    [Theory]
    [MemberData(nameof(Repeated))]
    public void Half_a_rep_does_not_count_and_is_told(Movement movement)
    {
        var played = Sets.Play(movement, new RepPlan(), new RepPlan(Depth: Sets.HalfDepth(movement)), new RepPlan());

        Assert.Equal(2, played.Reps.Count);
        Assert.Equal(1, played.Engine.NotCounted);
        var kinds = played.Events.Where(e => e is RepDone or NotCounted).Select(e => e.GetType()).ToList();
        Assert.Equal([typeof(RepDone), typeof(NotCounted), typeof(RepDone)], kinds);
    }

    [Theory]
    [MemberData(nameof(Repeated))]
    public void A_rep_that_just_counts_is_called_shallow(Movement movement)
    {
        var spec = MoveRules.Of(movement);
        var played = Sets.Play(movement, new RepPlan(Depth: Sets.ShallowDepth(movement)));

        var rep = Assert.Single(played.Reps);
        Assert.InRange(rep.Peak, spec.Counts, spec.Clean);
        Assert.Equal([Fault.Shallow], rep.Faults.Select(f => f.Fault));
        Assert.InRange(rep.Score, 100 - MoveSpec.ShallowWeight, 100 - MoveSpec.ShallowWeight / 2);
    }

    [Theory]
    [MemberData(nameof(EveryFault))]
    public void Each_fault_is_found_and_nothing_else(Movement movement, Fault fault)
    {
        var played = Sets.Play(movement, new RepPlan(), Sets.With(fault));

        Assert.Equal(2, played.Reps.Count);
        Assert.Empty(played.Reps[0].Faults);
        var found = Assert.Single(played.Reps[1].Faults);
        Assert.Equal(fault, found.Fault);
        Assert.True(found.Severity > 0.25, $"severity {found.Severity}");
        Assert.True(played.Reps[1].Score <= 100 - MoveRules.Of(movement).CheckOf(fault)!.Weight / 2);
    }

    [Theory]
    [MemberData(nameof(EveryFault))]
    public void A_fault_shows_on_the_page_while_it_happens(Movement movement, Fault fault)
    {
        var clean = Sets.Play(movement, new RepPlan());
        var faulty = Sets.Play(movement, Sets.With(fault));

        Assert.DoesNotContain(clean.Lives, l => l.Now.Count > 0);
        Assert.Contains(faulty.Lives, l => l.Now.Contains(fault));
    }

    [Theory]
    [MemberData(nameof(Repeated))]
    public void A_jittering_tracker_changes_no_count(Movement movement)
    {
        for (var seed = 1; seed <= 12; seed++)
        {
            var view = Figure.Usual(movement) with { Noise = 9, Seed = seed };
            var played = Sets.Play(movement, view, new RepPlan(), new RepPlan(Depth: Sets.HalfDepth(movement)), new RepPlan(), new RepPlan(), new RepPlan(Seconds: 4));

            Assert.Equal(4, played.Reps.Count);
            Assert.Equal(1, played.Engine.NotCounted);
            Assert.All(played.Reps, r => Assert.Empty(r.Faults));
        }
    }

    [Theory]
    [MemberData(nameof(EveryFault))]
    public void A_camera_tipped_back_finds_the_same(Movement movement, Fault fault)
    {
        var view = Figure.Usual(movement) with { Tip = 18 };
        var played = Sets.Play(movement, view, new RepPlan(), Sets.With(fault));

        Assert.Empty(played.Reps[0].Faults);
        Assert.Equal([fault], played.Reps[1].Faults.Select(f => f.Fault));
    }

    [Fact]
    public void Seen_from_the_side_knees_are_not_judged_and_leaning_is()
    {
        var side = new FigureView(Turn: 90);
        var knees = Sets.Play(Movement.Squat, side, Sets.With(Fault.KneesIn)).Reps.Single();
        var chest = Sets.Play(Movement.Squat, side, Sets.With(Fault.ChestDown)).Reps.Single();

        Assert.Contains(Fault.KneesIn, knees.Unjudged);
        Assert.DoesNotContain(knees.Faults, f => f.Fault == Fault.KneesIn);
        Assert.Equal([Fault.ChestDown], chest.Faults.Select(f => f.Fault));
    }

    [Fact]
    public void Seen_from_the_front_leaning_is_not_judged_and_knees_are()
    {
        var front = new FigureView(Turn: 0);
        var knees = Sets.Play(Movement.Squat, front, Sets.With(Fault.KneesIn)).Reps.Single();
        var chest = Sets.Play(Movement.Squat, front, Sets.With(Fault.ChestDown)).Reps.Single();

        Assert.Equal([Fault.KneesIn], knees.Faults.Select(f => f.Fault));
        Assert.Contains(Fault.ChestDown, chest.Unjudged);
        Assert.DoesNotContain(chest.Faults, f => f.Fault == Fault.ChestDown);
    }

    [Theory]
    [InlineData(Movement.Squat, 90)]
    [InlineData(Movement.PushUp, 0)]
    public void With_the_far_side_hidden_reps_still_count(Movement movement, double turn)
    {
        var played = Sets.Play(movement, new FigureView(Turn: turn, HidesFar: true), new RepPlan(), new RepPlan(Depth: Sets.HalfDepth(movement)), new RepPlan());

        Assert.Equal(2, played.Reps.Count);
        Assert.Equal(1, played.Engine.NotCounted);
    }

    [Fact]
    public void Sagging_hips_are_found_in_a_push_up_seen_exactly_from_the_side()
    {
        var rep = Sets.Play(Movement.PushUp, new FigureView(Turn: 0, HidesFar: true), Sets.With(Fault.HipsSag)).Reps.Single();

        Assert.Contains(rep.Faults, f => f.Fault == Fault.HipsSag);
        Assert.Contains(Fault.ElbowsOut, rep.Unjudged);
    }

    [Fact]
    public void A_rep_whose_end_nobody_saw_is_lost_and_told()
    {
        var frames = Figure.Set(Movement.Squat, [new RepPlan(), new RepPlan(), new RepPlan()]);

        // The body is out of sight from the bottom of the second rep until it would be standing again
        var hidden = frames.Select(f => f.T is > 5.6 and < 7.2 ? f with { Seen = new double[Frame.Count] } : f).ToList();
        var played = Sets.Play(Movement.Squat, hidden);

        Assert.Equal(2, played.Reps.Count);
        Assert.Equal(1, played.Engine.Lost);
        Assert.Single(played.Events.OfType<LostRep>());
        Assert.Single(played.Events.OfType<WentHidden>());
        Assert.Equal([true, false], played.Events.OfType<GotReady>().Select(r => r.IsFirst));
    }

    [Fact]
    public void A_rep_cut_off_by_the_end_of_the_set_is_not_counted()
    {
        var frames = Figure.Set(Movement.PushUp, [new RepPlan(), new RepPlan()]);
        var played = Sets.Play(Movement.PushUp, frames.Where(f => f.T < 5.4).ToList());

        Assert.Single(played.Reps);
        Assert.Equal(1, played.Engine.Lost);
    }

    [Fact]
    public void Frames_that_come_late_or_twice_are_ignored()
    {
        var frames = Figure.Set(Movement.Squat, [new RepPlan(), new RepPlan()]);
        var doubled = frames.SelectMany((f, i) => i > 3 ? new[] { f, frames[i - 3], f } : [f]).ToList();

        // The same reps as without them, to the degree: a frame taken twice or out of turn would bend the smoothed joints
        var (plain, played) = (Sets.Play(Movement.Squat, frames).Reps, Sets.Play(Movement.Squat, doubled).Reps);
        Assert.Equal(2, played.Count);
        Assert.Equal(plain.Select(r => (r.No, r.Start, r.End, r.Peak, r.Score)), played.Select(r => (r.No, r.Start, r.End, r.Peak, r.Score)));
    }

    [Fact]
    public void A_silence_in_the_middle_of_a_rep_loses_it_when_frames_come_again()
    {
        // No frame at all arrives for 20 seconds from the bottom of the second rep, as when the connection stalls. The page itself sends frames without a body
        var frames = Figure.Set(Movement.Squat, [new RepPlan(), new RepPlan(), new RepPlan()]);
        var cut = frames.Where(f => f.T <= 5.6).Concat(frames.Where(f => f.T > 5.6).Select(f => f with { T = f.T + 20 })).ToList();
        var played = Sets.Play(Movement.Squat, cut);

        Assert.Equal(1, played.Engine.Lost);
        Assert.Single(played.Events.OfType<WentHidden>());
        Assert.Equal(1, played.Reps.Count(r => r.End < 5.6));
    }

    [Fact]
    public void Standing_about_is_no_rep()
    {
        var played = Sets.Play(Movement.Squat, new FigureView(Noise: 12), new RepPlan(Depth: 0.2), new RepPlan(Depth: 0.25));

        Assert.Empty(played.Reps);
        Assert.Equal(0, played.Engine.NotCounted);
    }

    [Fact]
    public void A_frame_shows_the_angles_of_the_movement()
    {
        var played = Sets.Play(Movement.Squat, new RepPlan());
        var deepest = played.Lives.MinBy(l => l.Angles[0] ?? 999)!;

        // The knee angle of a full squat, left and right alike
        Assert.InRange(deepest.Angles[0]!.Value, 70, 100);
        Assert.InRange(deepest.Angles[1]!.Value, 70, 100);
        Assert.InRange(played.Lives[5].Angles[0]!.Value, 165, 180);
    }

    [Fact]
    public void Squats_to_thighs_level_that_the_pose_model_watched_from_the_side_all_count()
    {
        // 22 seconds of what MediaPipe's pose model made of a film of a man squatting, seen exactly from the side: five squats and the start of a sixth
        var played = Sets.Play(Movement.Squat, Sets.Recorded("squat-side"), finish: false);
        var told = string.Join("; ", played.Reps.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.No}: {r.Peak:0} {r.Score} [{string.Join(",", r.Faults.Select(f => f.Fault))}]")));

        Assert.True(played.Reps.Count == 5, told);
        Assert.Equal(0, played.Engine.NotCounted);
        Assert.Equal(0, played.Engine.Lost);
        Assert.All(played.Reps, r => Assert.DoesNotContain(r.Faults, f => f.Fault == Fault.Shallow));

        // From the side nobody can tell whether the knees move toward each other, and the rules say so
        Assert.All(played.Reps, r => Assert.Contains(Fault.KneesIn, r.Unjudged));
        Assert.True(played.Reps.All(r => r.Score >= 80), told);
    }

    [Fact]
    public void Push_ups_that_the_pose_model_watched_from_the_side_all_count()
    {
        // 25 seconds of what MediaPipe's pose model made of a film of a man doing push-ups, seen from the side
        var played = Sets.Play(Movement.PushUp, Sets.Recorded("pushup-side"), finish: false);
        var told = string.Join("; ", played.Reps.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.No}: {r.Peak:0} {r.Score} [{string.Join(",", r.Faults.Select(f => f.Fault))}]"))) + $" not counted {played.Engine.NotCounted}";

        Assert.True(played.Reps.Count == 9, told);
        Assert.All(played.Reps, r => Assert.Empty(r.Faults));

        // The film is eight seconds played three times over, and it ends on the way down: each time it starts again is a dip that stops halfway
        Assert.True(played.Engine.NotCounted == 3, told);
        Assert.All(played.Reps, r => Assert.Contains(Fault.ElbowsOut, r.Unjudged));
    }
}
