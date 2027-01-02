public class TimingTests
{
    private static readonly Verse[] Lines = [new("I ran for the bus", ["t"]), new("Nina take a bow", [])];

    private static List<SungWord> Heard(string text) => [.. text.Split(' ').Select((w, i) => new SungWord(w, i, i + 0.8))];

    [Fact]
    public void Every_word_gets_the_time_it_was_heard()
    {
        var (lines, heard) = Timing.Align(Lines, Heard("I ran for the bus Nina, take a bow!"));
        Assert.Equal(1, heard);
        Assert.Equal([5.0, 6, 7, 8], lines[1].Words.Select(w => w.Start));
        Assert.Equal(["t"], lines[0].From);
    }

    [Fact]
    public void Words_that_the_listener_added_or_missed_do_not_move_the_others()
    {
        var (lines, heard) = Timing.Align(Lines, Heard("ooh yeah I ran the buzz Nina take a bow"));
        Assert.Equal(8 / 9.0, heard, 3);
        Assert.Equal([2.0, 3], lines[0].Words.Take(2).Select(w => w.Start));
        Assert.InRange(lines[0].Words[2].Start, 3.8, 4);
        Assert.Equal(5, lines[0].Words[4].Start);
        Assert.Equal(6, lines[1].Words[0].Start);
    }

    [Fact]
    public void Another_song_is_noticed() => Assert.True(Timing.Align(Lines, Heard("la la la something else entirely la la la")).Heard < Timing.Enough);

    [Fact]
    public void Time_never_runs_back()
    {
        var heard = Heard("I ran for the bus Nina take a bow");
        heard[4] = heard[4] with { Start = 1.5, End = 1.6 };
        var starts = Timing.Align(Lines, heard).Lines.SelectMany(l => l.Words).Select(w => w.Start).ToList();
        Assert.Equal(starts.Order(), starts);
    }

    [Fact]
    public void A_song_that_nobody_heard_still_has_times()
    {
        var (lines, heard) = Timing.Align(Lines, []);
        Assert.Equal(0, heard);
        Assert.All(lines.SelectMany(l => l.Words), w => Assert.True(w.End > w.Start));
    }
}
