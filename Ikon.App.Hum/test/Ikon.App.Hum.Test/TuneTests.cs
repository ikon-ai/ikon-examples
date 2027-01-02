public class TuneTests
{
    [Fact]
    public void What_is_no_tune_is_refused()
    {
        Assert.Null(TuneRules.Check(Tunes.Major with { Notes = [] }));
        Assert.Null(TuneRules.Check(Tunes.Major with { Bars = 5 }));
        Assert.Null(TuneRules.Check(Tunes.Major with { Tempo = double.NaN }));
        Assert.Null(TuneRules.Check(Tunes.Major with { Notes = [new Note(9999, 4, 60)] }));
    }

    [Fact]
    public void Notes_from_a_browser_are_put_in_order_and_do_not_overlap()
    {
        var tune = TuneRules.Check(Tunes.Major with { Notes = [new Note(8, 90, 300), new Note(0, 20, 60), new Note(8, 2, 61)] })!;

        Assert.Equal([(0, 8, 60), (8, 64, 108)], tune.Notes.Select(n => (n.At, n.Long, n.Pitch)));
    }

    [Fact]
    public void A_wrong_note_can_be_moved_or_taken_away()
    {
        Assert.Equal(72, TuneRules.Move(Tunes.Major, 1, 72).Notes[1].Pitch);
        Assert.Same(Tunes.Major, TuneRules.Move(Tunes.Major, 99, 72));

        var shorter = TuneRules.Drop(Tunes.Major, 1);
        Assert.Equal(8, shorter.Notes[0].Long);
        Assert.Equal(Tunes.Major.Notes.Count - 1, shorter.Notes.Count);
    }

    [Fact]
    public void A_part_sung_over_the_band_is_brought_to_the_scale_and_the_chords()
    {
        var chords = Harmony.For(Tunes.Major, null, isRich: false);

        // Starts before the last bar line and goes round, a semitone out of the scale
        var part = TuneRules.FitPart([new Note(56, 8, 63), new Note(64, 4, 68), new Note(70, 2, 70)], Tunes.Major, chords);

        Assert.All(part, n => Assert.Contains(n.Pitch % 12, Scale.Of(7, false)));
        Assert.All(part, n => Assert.InRange(n.At, 0, 63));
        Assert.Equal(0, part[0].At);
        Assert.Contains(part[0].Pitch % 12, chords[0].Tones);
    }
}

public class TimelineTests
{
    private static readonly Score Score = Arranger.Arrange(Tunes.Song(Tunes.Major, "folk"));

    [Theory]
    [InlineData(1000)]
    [InlineData(3170)]
    [InlineData(9599)]
    [InlineData(65432)]
    public void A_change_lands_on_a_bar_line_that_everybody_can_still_be_told_about(double now)
    {
        var cue = new Cue(1, Score, 500, 0, 2);

        var next = Timeline.Change(cue, 2, Score, now);

        Assert.True(next.StartsAt >= now + Timeline.AheadMs);
        Assert.True(next.StartsAt < now + Timeline.AheadMs + cue.BarMs + 0.001);
        var bars = (next.StartsAt - cue.StartsAt) / cue.BarMs;
        Assert.Equal(Math.Round(bars), bars, 6);
        Assert.Equal((int)Math.Round(bars) % Score.Bars, next.FromBar);
    }

    [Fact]
    public void A_new_tune_starts_within_two_seconds_after_a_count()
    {
        foreach (var tempo in new[] { 50.0, 75, 100, 140, 200 })
        {
            var cue = Timeline.Begin(1, Score with { Tempo = tempo }, now: 0);

            Assert.InRange(cue.StartsAt, 400, 1900);
            Assert.True(cue.CountIn >= 1 && cue.StartsAt - cue.CountIn * cue.BeatMs >= 200);
        }
    }

    [Fact]
    public void A_waltz_made_of_the_same_tune_goes_on_at_the_same_place()
    {
        var waltz = Score with { Meter = 3, Bars = Score.Bars * 2 };

        var next = Timeline.Change(new Cue(1, Score, 0, 0, 0), 2, waltz, now: 0);

        Assert.Equal(Timeline.NextBar(new Cue(1, Score, 0, 0, 0), 0).Bar * 2, next.FromBar);
    }
}
