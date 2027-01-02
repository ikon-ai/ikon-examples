public class DirectionTests
{
    [Theory]
    [InlineData("bossa nova", "bossa")]
    [InlineData("Make it a waltz, please!", "waltz")]
    [InlineData("more like reggae", "reggae")]
    public void A_style_is_understood_without_an_ai(string words, string style)
    {
        Assert.Equal(style, Words.Read(words)?.Style);
    }

    [Fact]
    public void Players_are_sent_out_and_called_in_and_given_the_tune()
    {
        Assert.Equal([Player.Drums], Words.Read("drums out")!.Out!);
        Assert.Equal([Player.Bass], Words.Read("no bass")!.Out!);
        Assert.Equal([Player.Drums], Words.Read("bring back the drums")!.In!);
        Assert.Equal(["flute"], Words.Read("Add a flute")!.Sounds!);
        Assert.Equal(Player.Horn, Words.Read("Let the trumpet take it")!.Lead);
        Assert.Equal(Mood.Sad, Words.Read("more sad")!.Mood);
        Assert.True(Words.Read("a bit faster")!.Speed > 1);
    }

    [Theory]
    [InlineData("like rain on a tin roof")]
    [InlineData("faster but only when the drums are out")]
    [InlineData("not sad")]
    [InlineData("surullisempi")]
    [InlineData("")]
    public void What_needs_thought_goes_to_the_ai(string words)
    {
        Assert.Null(Words.Read(words));
    }

    [Fact]
    public void Sadder_is_the_same_tune_in_minor_and_slower()
    {
        var song = Directing.Apply(Song.From(Tunes.Major), new Direction(Mood: Mood.Sad));

        Assert.True(song.Tune is { IsMinor: true, Tonic: 7, Tempo: < 100 });
        Assert.Equal(Tunes.Major.Notes.Select(n => n.At), song.Tune.Notes.Select(n => n.At));
        Assert.Equal(70, song.Tune.Notes[1].Pitch);
        Assert.Equal(Tunes.Major.Notes.Select(n => n.Pitch), TuneRules.Recolour(song.Tune, isMinor: false).Notes.Select(n => n.Pitch));
    }

    [Fact]
    public void A_style_never_makes_a_tune_a_different_one_by_its_speed()
    {
        var slow = Song.From(Tunes.Major with { Tempo = 60 });

        Assert.InRange(Directing.Apply(slow, new Direction(Style: "disco")).Tune.Tempo, 60, 78.01);
    }

    [Fact]
    public void Four_beats_become_three_and_the_tune_keeps_its_order()
    {
        var waltz = TuneRules.Rebar(Tunes.Major, 3);

        Assert.Equal((3, 8), (waltz.Meter, waltz.Bars));
        Assert.Equal(Tunes.Major.Notes.Select(n => n.Pitch), waltz.Notes.Select(n => n.Pitch));
        // What was on a bar line or half a bar is on a bar line now
        Assert.All(Tunes.Major.Notes.Zip(waltz.Notes).Where(p => p.First.At % 8 == 0), p => Assert.Equal(0, p.Second.At % 12));
    }

    [Fact]
    public void The_tune_is_never_left_without_a_player()
    {
        var all = Enum.GetValues<Player>();

        var song = Directing.Apply(Song.From(Tunes.Major), new Direction(Out: all));

        Assert.DoesNotContain(song.Plan.Lead, song.Plan.Out);
        Assert.NotEmpty(Arranger.Arrange(song).Notes);
    }

    [Fact]
    public void Numbers_beyond_all_measure_are_kept_playable()
    {
        var song = Directing.Apply(Song.From(Tunes.Minor), new Direction(Speed: 900, Energy: 50, Shift: 99, Chords: ["X", "i"], Enters: [9, -4, 0, 0, 0]));

        Assert.InRange(song.Tune.Tempo, TuneRules.Slowest, TuneRules.Fastest);
        Assert.InRange(song.Plan.Energy, 0, 3);
        Assert.NotEmpty(Arranger.Arrange(song).Notes);
    }
}
