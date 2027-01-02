/// <summary>What a press is for, when a set ends by itself, and which of the coach's lines are spoken and kept.</summary>
public class PageTests
{
    private static readonly DateTimeOffset Noon = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_press_holds_for_the_screen_it_was_made_on_and_no_later_one()
    {
        // "Use my camera" pressed in state 4. The camera takes seconds to open, and the person opens their sets meanwhile: state 5
        var press = Press.Read("live:Squat:4")!;

        Assert.Equal(("live", "Squat", 4), (press.Verb, press.About, press.No));
        Assert.True(press.IsFor(4));
        Assert.False(press.IsFor(5));
        Assert.False(press.IsFor(3));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("live:Squat")]
    [InlineData("live:Squat:4:5")]
    [InlineData("live:Squat:")]
    [InlineData("live:Squat:-4")]
    [InlineData("live:Squat: 4")]
    [InlineData("live:Squat:four")]
    [InlineData(":Squat:4")]
    public void What_is_not_a_press_is_not_read_as_one(string? what)
    {
        Assert.Null(Press.Read(what));
    }

    [Fact]
    public void A_set_by_camera_ends_after_standing_still_once_there_is_a_rep()
    {
        Assert.Null(Ending.Of(isCamera: true, reps: 3, t: 27.9, restingSince: 20, hiddenSince: double.NaN));
        Assert.Equal(Ended.Rested, Ending.Of(isCamera: true, reps: 3, t: 28, restingSince: 20, hiddenSince: double.NaN));

        // Standing still before the first rep is getting ready, and a sample ends when its frames do
        Assert.Null(Ending.Of(isCamera: true, reps: 0, t: 28, restingSince: 20, hiddenSince: double.NaN));
        Assert.Null(Ending.Of(isCamera: false, reps: 3, t: 28, restingSince: 20, hiddenSince: double.NaN));
    }

    [Fact]
    public void A_set_without_a_rep_ends_too()
    {
        // Only part of the body is in the picture, so nothing counts and nobody is ever at rest
        Assert.Null(Ending.Of(isCamera: true, reps: 0, t: Ending.NothingEnds - 1, restingSince: double.NaN, hiddenSince: double.NaN));
        Assert.Equal(Ended.NothingCounted, Ending.Of(isCamera: true, reps: 0, t: Ending.NothingEnds, restingSince: double.NaN, hiddenSince: double.NaN));

        // The longest set is the longest whatever was counted, by camera or not
        Assert.Equal(Ended.TooLong, Ending.Of(isCamera: false, reps: 0, t: Ending.LongestSet, restingSince: double.NaN, hiddenSince: double.NaN));
        Assert.Equal(Ended.TooLong, Ending.Of(isCamera: true, reps: 5, t: Ending.LongestSet, restingSince: double.NaN, hiddenSince: double.NaN));
        Assert.Equal(Ended.TooMany, Ending.Of(isCamera: true, reps: Ending.MostReps, t: 200, restingSince: double.NaN, hiddenSince: double.NaN));
        Assert.Null(Ending.Of(isCamera: true, reps: 5, t: 300, restingSince: double.NaN, hiddenSince: double.NaN));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void A_set_somebody_walked_away_from_ends(int reps)
    {
        Assert.Null(Ending.Of(isCamera: true, reps, t: 40 + Ending.AwayEnds - 1, restingSince: double.NaN, hiddenSince: 40));
        Assert.Equal(Ended.Away, Ending.Of(isCamera: true, reps, t: 40 + Ending.AwayEnds, restingSince: double.NaN, hiddenSince: 40));
    }

    [Fact]
    public void Walking_out_of_the_picture_is_told_within_seconds_and_ends_the_set()
    {
        // Two squats, and then the page goes on sending frames in which the tracker found nobody: no joint is seen
        var frames = Figure.Set(Movement.Squat, [new RepPlan(), new RepPlan()]);
        var left = frames[^1].T;

        for (var i = 1; i <= 40 * 15; i++)
        {
            frames.Add(new Frame(left + i / 15.0, new Vec3[Frame.Count], new double[Frame.Count]));
        }

        var engine = new Engine(Movement.Squat);
        var (reps, toldAt, endedAt) = (0, double.NaN, double.NaN);
        Ended? ended = null;

        foreach (var frame in frames)
        {
            var events = engine.Step(frame).Events;
            reps += events.OfType<RepDone>().Count();
            toldAt = events.OfType<WentHidden>().Any() ? frame.T : toldAt;

            if (Ending.Of(isCamera: true, reps, frame.T, engine.RestingSince, engine.HiddenSince) is { } why)
            {
                (ended, endedAt) = (why, frame.T);
                break;
            }
        }

        Assert.Equal(2, reps);
        Assert.InRange(toldAt - left, 0.9, 1.3);
        Assert.Equal(Ended.Away, ended);
        Assert.InRange(endedAt - left, Ending.AwayEnds - 0.2, Ending.AwayEnds + 0.3);
    }

    [Fact]
    public void The_sound_of_a_line_is_not_played_in_the_next_set()
    {
        var telling = new Telling();
        var (line, isHeard) = telling.Next(set: 7, "Your form held from the first rep to the last.", isCount: false, isSilent: false, Noon);

        Assert.True(isHeard);
        Assert.True(telling.MayPlay(7, line, nowSet: 7));

        // "Again" was pressed while the sound was being made: the page is in set 8, where lines are numbered from 1 again
        Assert.False(telling.MayPlay(7, line, nowSet: 8));
        Assert.Equal(1, telling.Next(set: 8, "I can see you. Start when you like.", isCount: false, isSilent: false, Noon).Line);
        Assert.False(telling.MayPlay(7, line, nowSet: 8));
    }

    [Fact]
    public void A_count_that_is_kept_quiet_does_not_silence_the_correction_before_it()
    {
        var telling = new Telling();
        var fix = telling.Next(set: 3, "Knees are drifting inward. Press them out.", isCount: false, isSilent: false, Noon);

        // The next rep ends while the correction is still being made into sound
        var count = telling.Next(set: 3, "Four.", isCount: true, isSilent: false, Noon.AddSeconds(1));

        Assert.False(count.IsHeard);
        Assert.NotEqual(fix.Line, count.Line);
        Assert.True(telling.MayPlay(3, fix.Line, nowSet: 3));

        // Something else that is to be heard does take its place
        var next = telling.Next(set: 3, "That one was too shallow to count.", isCount: false, isSilent: false, Noon.AddSeconds(2));
        Assert.False(telling.MayPlay(3, fix.Line, nowSet: 3));
        Assert.True(telling.MayPlay(3, next.Line, nowSet: 3));
    }

    [Fact]
    public void A_count_is_spoken_once_the_line_before_it_is_over_and_nothing_is_with_the_voice_off()
    {
        var telling = new Telling();
        telling.Next(set: 3, "Better.", isCount: false, isSilent: false, Noon);
        telling.Plays(Noon, seconds: 1.5);

        Assert.False(telling.Next(set: 3, "Two.", isCount: true, isSilent: false, Noon.AddSeconds(1.4)).IsHeard);
        Assert.True(telling.Next(set: 3, "Three.", isCount: true, isSilent: false, Noon.AddSeconds(4)).IsHeard);
        Assert.False(telling.Next(set: 3, "Chest up.", isCount: false, isSilent: true, Noon.AddSeconds(9)).IsHeard);
        Assert.Equal(4, telling.Turn(3));
        Assert.Equal(0, telling.Turn(4));
    }

    [Fact]
    public void A_greeting_a_model_built_on_somebodys_sets_is_theirs_with_or_without_the_warning()
    {
        var sheet = new CueSheet("Last time your knees drifted in, so think about pressing them out.", new Dictionary<Fault, IReadOnlyList<string>> { [Fault.KneesIn] = ["Spread the floor."] });
        var ready = new Cue(CueKind.Ready);

        // Only a ready line may be kept as a sound file for everybody
        var first = Lines.Choose(Movement.Squat, ready, sheet, 0, withWarning: true);
        Assert.False(first.IsReady);
        Assert.Equal($"{sheet.Opening} {Lines.StopOnPain}", first.Text);
        Assert.False(Lines.Choose(Movement.Squat, ready, sheet, 0).IsReady);

        // Without a model's greeting the app's own is said, and that is the same for everybody
        Assert.Equal(new Line($"{Lines.Ready} {Lines.StopOnPain}", true), Lines.Choose(Movement.Squat, ready, null, 0, withWarning: true));
        Assert.True(Lines.Choose(Movement.Squat, ready, new CueSheet("", sheet.Fixes), 0).IsReady);
    }

    [Fact]
    public void A_models_way_to_ask_for_a_change_is_its_own_and_the_apps_are_ready_lines()
    {
        var sheet = new CueSheet("", new Dictionary<Fault, IReadOnlyList<string>> { [Fault.KneesIn] = ["Spread the floor."] });
        var said = Enumerable.Range(0, 3).Select(turn => Lines.Choose(Movement.Squat, new Cue(CueKind.Fix, Fault.KneesIn, 1), sheet, turn)).ToList();

        Assert.Equal(new Line("Spread the floor.", false), Assert.Single(said, line => !line.IsReady));
        Assert.All(said.Where(line => line.IsReady), line => Assert.Contains(line.Text, Lines.Fixes(Movement.Squat, Fault.KneesIn)));
        Assert.True(Lines.Choose(Movement.Squat, new Cue(CueKind.Count, Number: 4), sheet, 0).IsReady);
    }
}
