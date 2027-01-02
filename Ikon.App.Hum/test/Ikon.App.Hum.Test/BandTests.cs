public sealed class BandTests
{
    private const int Ann = 11;
    private const int Ben = 12;

    private static Band Playing()
    {
        var band = new Band(Tunes.Song(Tunes.Major, "folk") with { Name = "Kept one" }, 0, isGuestTune: false, keptId: "abc");
        band.Join(Ann);
        band.Join(Ben);
        return band;
    }

    [Fact]
    public void An_undo_brings_back_the_song_and_its_link()
    {
        var band = Playing();
        var before = band.View();
        band.Change(song => Directing.Apply(song, new Direction(Style: "bossa")), 1000);

        Assert.Null(band.View().KeptId);
        band.Undo(2000);
        Assert.Equal(before.Song, band.View().Song);
        Assert.Equal("abc", band.View().KeptId);
        Assert.False(band.View().CanUndo);
    }

    /// <summary>The page holds a recording for each hum. "Begin with my own humming" sends the one that this names.</summary>
    [Fact]
    public void The_humming_that_goes_with_a_song_is_the_one_it_came_from()
    {
        var band = Playing();
        band.Begin(Song.From(Tunes.Major), 0, take: new Take(Ann, 1));
        band.Begin(Song.From(Tunes.Minor), 1000, take: new Take(Ann, 2));
        Assert.Equal(new Take(Ann, 2), band.View().Take);

        band.Undo(2000);
        Assert.Equal(new Take(Ann, 1), band.View().Take);

        // Another style is still the same humming, and a song from the shelf has none
        band.Change(song => Directing.Apply(song, new Direction(Style: "bossa")), 3000);
        Assert.Equal(new Take(Ann, 1), band.View().Take);
        band.Begin(Tunes.Song(Tunes.Waltz, "waltz"), 4000, keptId: "xyz");
        Assert.Null(band.View().Take);
    }

    [Fact]
    public void An_undo_does_not_play_the_voice_of_the_song_that_is_taken_back()
    {
        var band = Playing();
        band.Begin(Tunes.Song(Tunes.Waltz, "waltz"), 0, keptId: "xyz", voiceMs: 8000);
        Assert.Equal(8000, band.VoiceMs);

        band.Undo(20000);
        Assert.Equal(0, band.VoiceMs);
        Assert.Equal("Kept one", band.View().Song.Name);
    }

    [Fact]
    public void A_deleted_song_loses_its_link_and_an_undo_does_not_bring_it_back()
    {
        var band = Playing();
        band.Change(song => Directing.Apply(song, new Direction(Style: "bossa")), 1000);

        Assert.False(band.SetLost("abc"));
        band.Undo(2000);
        Assert.Null(band.View().KeptId);
        Assert.True(band.View().Song.Name == "Kept one");

        var other = Playing();
        Assert.False(other.SetLost("another"));
        Assert.True(other.SetLost("abc"));
        Assert.Null(other.View().KeptId);
    }

    [Fact]
    public void A_checked_name_goes_to_the_kept_song_only_while_the_band_plays_it()
    {
        var band = Playing();
        band.SetKept("new");
        Assert.True(band.Rename("new", "Rain on tin"));
        Assert.Equal("Rain on tin", band.View().Song.Name);

        band.Begin(Song.From(Tunes.Minor), 1000);
        Assert.False(band.Rename("new", "Late name"));
        Assert.Equal("", band.View().Song.Name);
    }

    [Fact]
    public void A_name_that_nobody_has_checked_is_not_shown_to_others()
    {
        Assert.Equal(SongName.Ready, SongName.Shown("Anything at all", isChecked: false));
        Assert.Equal("Rain on tin", SongName.Shown("Rain on tin", isChecked: true));
        Assert.Equal(SongName.Ready, SongName.Clean("   "));
        Assert.Equal(SongName.Longest, SongName.Clean(new string('a', 90)).Length);
    }

    [Fact]
    public void A_day_ends_for_wishes_and_for_kept_songs_on_their_own()
    {
        Assert.Null(Allowance.WhyNot(Costly.Answer, Allowance.Most(Costly.Answer)));
        Assert.NotNull(Allowance.WhyNot(Costly.Answer, Allowance.Most(Costly.Answer) + 1));
        Assert.Null(Allowance.WhyNot(Costly.Keep, Allowance.Most(Costly.Keep)));
        Assert.NotNull(Allowance.WhyNot(Costly.Keep, Allowance.Most(Costly.Keep) + 1));

        // Two hours of humming and wishing, one every half minute
        Assert.True(Allowance.Most(Costly.Answer) >= 240);
    }

    [Fact]
    public void An_idea_that_comes_too_late_changes_nothing()
    {
        var band = Playing();
        var version = band.Begin(Song.From(Tunes.Minor), 0);
        band.Change(song => Directing.Apply(song, new Direction(Style: "reggae")), 1000);

        Assert.False(band.Change(song => Directing.Apply(song, new Direction(Style: "disco")), 2000, onlyFor: version, isOwn: false));
        Assert.Equal("reggae", band.View().Song.Plan.Style);
    }

    [Fact]
    public void An_idea_in_time_is_used_and_is_no_step_of_its_own_to_undo()
    {
        var band = Playing();
        var version = band.Begin(Song.From(Tunes.Minor), 0);

        Assert.True(band.Change(song => Directing.Apply(song, new Direction(Style: "reggae")), 1000, onlyFor: version, isOwn: false));
        band.Undo(2000);
        Assert.Equal("Kept one", band.View().Song.Name);
    }

    [Fact]
    public void A_player_belongs_to_one_person_and_comes_back_to_the_band_when_they_leave()
    {
        var band = Playing();
        band.Take(Player.Horn, Ann, 0);

        Assert.NotNull(band.WhyNotTake(Player.Horn, Ben));
        band.Take(Player.Horn, Ben, 100);
        Assert.True(band.IsTakenBy(Player.Horn, Ann));
        Assert.DoesNotContain(band.Cue.Score.Notes, n => n.Player == Player.Horn);
        Assert.NotEqual(Player.Horn, band.View().Lead);

        Assert.True(band.Leave(Ann, 200));
        Assert.Contains(band.Cue.Score.Notes, n => n.Player == Player.Horn);
        Assert.Null(band.WhyNotTake(Player.Horn, Ben));
    }

    [Fact]
    public void Taking_another_player_gives_the_first_one_back()
    {
        var band = Playing();
        band.Take(Player.Drums, Ann, 0);
        band.Take(Player.Bass, Ann, 100);

        Assert.False(band.IsTakenBy(Player.Drums, Ann));
        Assert.Contains(band.Cue.Score.Notes, n => n.Player == Player.Drums);
    }

    [Fact]
    public void A_colour_that_became_free_is_used_again()
    {
        var band = Playing();
        band.Leave(Ann, 0);
        band.Join(13);

        Assert.Equal(2, band.View().People.Select(p => p.Color).Distinct().Count());
    }

    [Fact]
    public void Ready_tunes_are_within_the_rules()
    {
        foreach (var song in ReadyTunes.All)
        {
            var checkedTune = TuneRules.Check(song.Tune);
            Assert.NotNull(checkedTune);
            Assert.Equal(song.Tune.Notes, checkedTune.Notes);
            Assert.All(song.Tune.Notes, n => Assert.True(Scale.Of(song.Tune.Tonic, song.Tune.IsMinor).Contains(n.Pitch % 12) || (song.Tune.IsMinor && n.Pitch % 12 == (song.Tune.Tonic + 11) % 12), $"{song.Name}: {n}"));
        }
    }

    [Fact]
    public void What_an_ai_makes_up_does_not_reach_the_band()
    {
        var direction = new BandIdea { Style = "opera", Lead = "Singer", Speed = 90, Energy = 40, In = ["3", "Reed", "Choir"], Higher = 50, Enters = [1, 2] }.ToDirection();
        var before = Tunes.Song(Tunes.Major, "folk");
        var after = Directing.Apply(before, direction);

        Assert.Null(direction.Lead);
        Assert.Equal([Player.Reed], direction.In!);
        Assert.Null(direction.Enters);
        Assert.Equal("folk", after.Plan.Style);
        Assert.InRange(after.Tune.Tempo, TuneRules.Slowest, TuneRules.Fastest);
        Assert.InRange(after.Plan.Energy, 0, 3);
    }
}
