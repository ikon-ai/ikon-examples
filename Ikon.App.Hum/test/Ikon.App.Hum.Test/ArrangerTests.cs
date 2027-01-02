public class ArrangerTests
{
    public static TheoryData<string> StyleIds => [.. Styles.All.Select(s => s.Id)];

    [Theory]
    [MemberData(nameof(StyleIds))]
    public void The_tune_is_played_as_it_was_hummed(string style)
    {
        foreach (var tune in new[] { Tunes.Major, Tunes.Minor, Tunes.Waltz })
        {
            var song = Tunes.Song(tune, style);
            var score = Arranger.Arrange(song);
            var first = score.Notes.Where(n => n.Player == score.Leads[0] && (n.IsPickup || n.Start < song.Tune.Steps * Score.TicksPerStep - 4 * Score.TicksPerStep)).ToList();

            foreach (var note in song.Tune.Notes.Where(n => n.At < song.Tune.Steps - 4))
            {
                var at = Desk.Ticks(Scale.Mod(note.At, score.Bars * song.Tune.StepsPerBar), Styles.Find(style).Swing);
                Assert.Contains(first, n => n.Pitch % 12 == note.Pitch % 12 && Math.Abs(n.Start - at) <= 2);
            }

            // And the instrument can play every note of it
            Assert.All(score.Notes.Where(n => n.Player == score.Leads[0]), n => Assert.InRange(n.Pitch, song.Plan.SoundOf(n.Player).Lowest, song.Plan.SoundOf(n.Player).Highest));
        }
    }

    [Theory]
    [MemberData(nameof(StyleIds))]
    public void The_bass_begins_every_chord_on_its_root(string style)
    {
        foreach (var tune in new[] { Tunes.Major, Tunes.Minor, Tunes.Waltz })
        {
            var song = Tunes.Song(tune, style);
            var score = Arranger.Arrange(song);

            foreach (var chord in score.Chords)
            {
                var at = Desk.Ticks(chord.At, Styles.Find(style).Swing);
                Assert.Contains(score.Notes, n => n.Player == Player.Bass && n.Pitch % 12 == chord.Root && Math.Abs(n.Start - at) <= 2);
            }
        }
    }

    [Theory]
    [MemberData(nameof(StyleIds))]
    public void Nobody_holds_a_note_that_rubs_against_the_tune(string style)
    {
        foreach (var tune in new[] { Tunes.Major, Tunes.Minor, Tunes.Waltz })
        {
            var song = Tunes.Song(tune, style);
            var score = Arranger.Arrange(song);
            var scale = Scale.Of(song.Tune.Tonic, song.Tune.IsMinor);
            var second = score.Notes.Where(n => n.Player is Player.Horn or Player.Reed && n.Player != score.Leads[1] && n.Start / (song.Tune.Steps * Score.TicksPerStep) == 1).ToList();
            var lead = score.Notes.Where(n => n.Player == score.Leads[1]).ToList();

            Assert.NotEmpty(second);
            Assert.All(second, n => Assert.True(scale.Contains(n.Pitch % 12) || score.Chords.Any(c => c.Tones.Contains(n.Pitch % 12))));

            foreach (var note in second.Where(n => n.Long > Score.TicksPerBeat))
            {
                // Also a note of the tune that begins while this one is held
                Assert.DoesNotContain(lead, l => l.Start < note.Start + note.Long && note.Start < l.Start + l.Long && Scale.Mod(l.Pitch - note.Pitch, 12) is 1 or 11);
            }
        }
    }

    [Fact]
    public void Everything_stays_within_the_loop_and_the_end_comes_after_it()
    {
        foreach (var style in Styles.All)
        {
            var score = Arranger.Arrange(Tunes.Song(Tunes.Minor, style.Id));
            var loop = score.Bars * score.TicksPerBar;

            Assert.All(score.Notes, n => Assert.InRange(n.Start, 0, loop));
            Assert.Contains(score.Notes, n => n.Start == loop && n.Player == Player.Bass);
            Assert.Equal(score.Bars * 5 * Pads.Count * Pads.NotesPerPad, score.Pads.Length);
        }
    }

    [Fact]
    public void Who_is_sent_out_is_not_heard_and_the_tune_goes_to_somebody_else()
    {
        var song = Directing.Apply(Song.From(Tunes.Major), new Direction(Out: [Player.Drums, Player.Horn]));
        var score = Arranger.Arrange(song);

        Assert.DoesNotContain(score.Notes, n => n.Player is Player.Drums or Player.Horn);
        Assert.Equal(Player.Reed, score.Leads[0]);
    }

    [Fact]
    public void A_knocked_rhythm_gets_a_tune_with_the_same_rhythm()
    {
        var tapped = Tunes.Of(4, 0, false, 2, "0@0+4 0@4+2 0@6+2 0@8+8 0@16+4 0@20+4 0@24+8") with { IsTapped = true };
        var score = Arranger.Arrange(Song.From(tapped));
        var lead = score.Notes.Where(n => n.Player == score.Leads[0] && n.Start < 32 * Score.TicksPerStep - 4).ToList();

        Assert.Equal(tapped.Notes.Count, lead.Count);
        Assert.True(lead.Select(n => n.Pitch).Distinct().Count() >= 3);
        Assert.Equal(0, lead[^1].Pitch % 12);
    }

    [Fact]
    public void Every_pad_fits_the_chord_of_its_bar()
    {
        var score = Arranger.Arrange(Tunes.Song(Tunes.Major, "swing"));

        for (var i = 0; i < score.Pads.Length; i++)
        {
            var bar = i / (5 * Pads.Count * Pads.NotesPerPad);
            var player = (Player)(i / (Pads.Count * Pads.NotesPerPad) % 5);

            if (player == Player.Drums || score.Pads[i] == 0)
            {
                continue;
            }

            var chord = Harmony.At(score.Chords, bar * 16, Tunes.Major);
            Assert.True(chord.Tones.Contains(score.Pads[i] % 12) || !chord.Tones.Any(t => (t + 1) % 12 == score.Pads[i] % 12));
        }
    }

    [Fact]
    public void Notes_travel_as_the_browser_reads_them()
    {
        // score.ts reads these eight bytes
        var bytes = new Score(100, 4, 4, 1, [], [], [new ScoreNote(Player.Reed, 71, 70000, 300, 0.5, IsPickup: true)], []).ToBytes();

        Assert.Equal([0x84, 71], bytes[..2]);
        Assert.Equal(300, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2)));
        Assert.Equal((70000u, 64u), (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)) & 0xFFFFFF, (uint)bytes[7]));
    }

    [Fact]
    public void The_files_of_sound_hold_every_instrument_and_the_drums_in_order()
    {
        var book = JsonDocument.Parse(Voice.Read("sounds.json")).RootElement;

        Assert.All(Sounds.All, s => Assert.True(book.TryGetProperty(s.Id, out _), s.Id));
        Assert.Equal(Enum.GetNames<Drum>().Select(n => n.ToLowerInvariant()), book.GetProperty("kit").EnumerateArray().Select(e => e[0].GetString()));
        Assert.All(Styles.All.SelectMany(s => s.Sounds), id => Assert.Contains(Sounds.All, s => s.Id == id));
    }
}
