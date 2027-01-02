public class JobTests
{
    /// <summary>Puts the sneaker down without a walk past the guards.</summary>
    private static Job At(char room, float x, float z)
    {
        var job = TestHouse.Job();
        job.Place(job.In(room, x, z));
        return job;
    }

    [Fact]
    public void Lamplight_gives_the_sneaker_away_and_darkness_hides_them()
    {
        var lit = At('A', 5, 2);
        lit.Pass(3, () => lit.Phase == JobPhase.Talking);
        Assert.Equal(JobPhase.Talking, lit.Phase);

        var dark = At('A', 5, 2);
        dark.Switch(0);
        dark.Pass(3);
        Assert.Equal(JobPhase.Sneaking, dark.Phase);
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(2)]
    public void Nobody_sees_through_a_wall_or_a_closed_door(float z)
    {
        var job = At('B', 1.5f, z);
        job.Switch(1);
        job.Guards[0].At = job.In('A', 7, z);
        job.Guards[0].Heading = MathF.PI / 2;
        job.Pass(1.5f);
        Assert.Equal(JobPhase.Sneaking, job.Phase);
        Assert.All(job.Guards, g => Assert.Equal(0, g.Notice));
    }

    [Theory]
    [InlineData(6f, 0f)]
    [InlineData(0f, -6f)]
    public void A_browser_cannot_jump_or_walk_through_walls(float x, float z)
    {
        var job = At('B', 1, 4);
        var before = job.At;
        Assert.False(job.Move(job.Placing, before with { X = before.X + x, Z = before.Z + z }, 0, true, 0.1f));
        Assert.Equal(before, job.At);
    }

    [Fact]
    public void A_locked_door_stays_shut_until_it_is_picked()
    {
        var job = TestHouse.Job();
        var door = job.Plan.Doors.ToList().FindIndex(d => d.Kind == DoorKind.Locked);
        var spot = job.Plan.Doors[door].Spot;
        job.WalkTo(spot with { Z = spot.Z + 0.5f });
        Assert.False(job.Move(job.Placing, spot with { Z = spot.Z - 0.5f }, 0, false, 1));

        job.Step(0.05f);
        job.Use();
        job.Pass(Feel.SecondsToPick + 0.2f);
        Assert.True(job.IsUnlocked(door));
        Assert.True(job.Move(job.Placing, spot with { Z = spot.Z - 0.5f }, 0, false, 1));
    }

    [Fact]
    public void Running_is_heard_and_tiptoeing_is_not()
    {
        var quiet = At('A', 9, 4);
        quiet.Switch(0);
        quiet.WalkTo(quiet.In('A', 6, 4));
        Assert.Equal(JobPhase.Sneaking, quiet.Phase);
        Assert.InRange(quiet.At.To(quiet.In('A', 6, 4)), 0, 0.02f);
        Assert.DoesNotContain(quiet.Guards, g => g.Doing is Doing.Wonder or Doing.Check);

        var loud = At('A', 9, 4);
        loud.Switch(0);
        loud.WalkTo(loud.In('A', 6, 4), isRunning: true, until: () => loud.Guards.Any(g => g.Doing is Doing.Wonder or Doing.Check));
        Assert.Contains(loud.Guards, g => g.Doing is Doing.Wonder or Doing.Check);
    }

    [Fact]
    public void Nobody_finds_who_hides_but_nobody_can_hide_before_a_guards_eyes()
    {
        var job = At('B', 6.5f, 1);
        job.Switch(1);
        job.Step(0.05f);
        job.Use();
        Assert.NotNull(job.HiddenIn);
        job.Guards[0].At = job.In('B', 4, 2);
        job.Guards[0].Heading = MathF.PI / 2;
        job.Pass(2);
        Assert.Equal(JobPhase.Sneaking, job.Phase);

        job.Use();
        job.Pass(0.4f);
        job.Use();
        Assert.Null(job.HiddenIn);
    }

    [Fact]
    public void The_job_ends_only_with_the_thing_in_its_place_and_the_sneaker_outside()
    {
        var job = TestHouse.Job();
        job.Step(0.05f);
        job.Use();
        Assert.Equal(JobPhase.Sneaking, job.Phase);

        job.Place(job.Plan.Goal.Spot);
        job.Step(0.05f);
        job.Use();
        Assert.True(job.IsGoalMet);
        Assert.False(job.HasThing);

        job.Place(job.Plan.Start);
        job.Step(0.05f);
        job.Use();
        Assert.Equal(JobPhase.Done, job.Phase);
    }

    [Fact]
    public void The_third_walk_to_the_door_ends_the_night_and_each_one_before_starts_again_outside()
    {
        var job = TestHouse.Job();

        for (var walk = 1; walk <= Feel.WalksToTheDoor; walk++)
        {
            Assert.Equal(JobPhase.Sneaking, job.Phase);
            job.Place(job.In('A', 4, 2));
            job.Pass(5, () => job.Phase == JobPhase.Talking);
            job.Answer(new Judgement("", 0, 0, "", false, 0), "Boo");
            job.Answer(new Judgement("", 0, 0, "", false, 0), "Boo");
            Assert.Equal(JobPhase.Escorted, job.Phase);
            job.Pass(6, () => job.Phase != JobPhase.Escorted);
            Assert.Equal(job.Plan.Start, job.At);
        }

        Assert.Equal(JobPhase.Over, job.Phase);
    }

    [Fact]
    public void A_good_story_lets_the_sneaker_pass_and_reaches_the_others_by_radio()
    {
        var job = At('A', 4, 2);
        job.Pass(5, () => job.Phase == JobPhase.Talking);
        var talker = job.Talker!;
        job.Answer(new Judgement("they're the plumber", 9, 0, "", false, 0), "I'm the plumber");
        job.Answer(new Judgement("", 9, 0, "", false, 0), "The pipes, you see");
        Assert.Equal(JobPhase.Sneaking, job.Phase);
        Assert.False(job.Story[0].IsKnownToAll);

        job.Place(job.Plan.Start);
        job.Pass(Feel.RadioTakes + 0.5f);
        Assert.True(job.Story[0].IsKnownToAll);
        Assert.True(talker.Pass > 0);
        Assert.Contains(job.Drain(), n => n.Kind == NewsKind.Radio && n.Text.Contains("plumber"));
    }

    [Fact]
    public void Saying_nothing_for_long_ends_at_the_door_but_not_while_somebody_speaks()
    {
        var job = At('A', 4, 2);
        job.Pass(5, () => job.Phase == JobPhase.Talking);
        job.IsPatienceHeld = true;
        job.Pass(Feel.SecondsToAnswer + 5);
        Assert.Equal(JobPhase.Talking, job.Phase);
        job.IsPatienceHeld = false;
        job.Pass(Feel.SecondsToAnswer + 1);
        Assert.Equal(1, job.TimesWalkedOut);
    }

    [Fact]
    public void A_guard_goes_where_a_good_call_sends_them_and_not_to_a_room_that_is_not_there()
    {
        var job = TestHouse.Job();
        Assert.False(job.Call(0, new CallJudgement("the boss", 10, "Ballroom", false)));
        Assert.True(job.Call(0, new CallJudgement("the boss", 10, "cellar", false)));
        job.Pass(12, () => job.Plan.RoomAt(job.Guards[0].At) == 1);
        Assert.Equal(1, job.Plan.RoomAt(job.Guards[0].At));
    }

    [Fact]
    public void A_guard_turns_the_lights_on_again()
    {
        var job = TestHouse.Job();
        job.Switch(0);
        job.Pass(Feel.SecondsOfDarkness - 1);
        Assert.False(job.IsLit(0));
        job.Pass(15, () => job.IsLit(0));
        Assert.True(job.IsLit(0));
    }

    [Fact]
    public void Running_from_a_guard_starts_a_chase_that_ends_out_of_sight()
    {
        var job = At('A', 4, 2);
        job.Pass(5, () => job.Phase == JobPhase.Talking);
        var guard = job.Talker!;
        job.Bolt();
        Assert.Equal(Doing.Chase, guard.Doing);
        job.Place(job.In('B', 9, 4));
        job.Pass(8, () => guard.Doing != Doing.Chase);
        Assert.NotEqual(Doing.Chase, guard.Doing);
        Assert.Equal(JobPhase.Sneaking, job.Phase);
    }

    [Fact]
    public void A_guard_who_runs_after_somebody_does_not_catch_them_through_a_wall()
    {
        var job = At('A', 4, 2);
        job.Pass(5, () => job.Phase == JobPhase.Talking);
        var guard = job.Talker!;
        job.Bolt();
        guard.Left = 0;
        guard.At = job.In('A', 9.1f, 0.5f);
        job.Place(job.In('B', -0.1f, 0.5f));
        Assert.InRange(guard.At.To(job.At), 0, 1.1f);
        job.Step(0.05f);
        Assert.Equal(JobPhase.Sneaking, job.Phase);
    }

    [Fact]
    public void Guards_quote_what_was_said_last_time_in_whole_words_and_cope_with_silence()
    {
        Assert.Null(Keepsakes.Greeting(null, mayQuote: true));
        var toTheSilent = Keepsakes.Greeting(new Met("test", "Ada", null!, false), mayQuote: true);
        Assert.NotNull(toTheSilent);
        Assert.DoesNotContain('“', toTheSilent);
        Assert.Contains("“I am the cleaner”", Keepsakes.Greeting(new Met("test", "Ada", Words.Beginning("I am the cleaner, honestly", 21), true), mayQuote: true), StringComparison.Ordinal);
    }

    [Fact]
    public void The_replay_shows_the_funniest_line_and_is_never_too_long()
    {
        var job = TestHouse.Job();
        var recorder = new Recorder(job);

        for (var i = 0; i < 6000; i++)
        {
            job.Step(0.05f);
            recorder.Look();

            if (i is 1000 or 2000 or 3000)
            {
                recorder.Say("You", $"Line {i}", i == 2000 ? 9 : 4);
                recorder.Say("Ada", "Oh?", 0);
            }
        }

        for (var i = 0; i < 20; i++)
        {
            recorder.Say("You", $"Later {i}", 3);
        }

        var replay = recorder.Finish("x", "Test");
        Assert.Equal("Line 2000", Assert.Single(replay.Lines, l => l.IsBest).Words);
        Assert.InRange(replay.Moments, 200, 422);
        Assert.Equal(replay.Moments * 3 * Recorder.BytesEach, replay.Path.Length);
    }
}
