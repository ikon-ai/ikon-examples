public class HarmonyTests
{
    [Fact]
    public void Chords_carry_the_long_notes_of_a_tune_and_end_at_home()
    {
        var chords = Harmony.For(Tunes.Major, null, isRich: false);

        Assert.Equal(7, chords[0].Root);
        Assert.Equal((7, Quality.Major), (chords[^1].Root, chords[^1].Quality));
        Assert.All(Tunes.Major.Notes.Where(n => n.Long >= 8), n => Assert.Contains(n.Pitch % 12, Harmony.At(chords, n.At, Tunes.Major).Tones));
    }

    [Fact]
    public void Chords_cover_the_whole_tune_without_a_gap()
    {
        foreach (var tune in new[] { Tunes.Major, Tunes.Minor, Tunes.Waltz })
        {
            var at = 0;

            foreach (var chord in Harmony.For(tune, null, isRich: true))
            {
                Assert.Equal(at, chord.At);
                at += chord.Long;
            }

            Assert.Equal(tune.Steps, at);
        }
    }

    [Fact]
    public void Wished_chords_are_used_where_they_fit_and_only_there()
    {
        // The second bar holds a long A over C and B: D7 and Am carry it, and F minor would hurt
        var chords = Harmony.For(Tunes.Major, ["I", "ii", "V", "I"], isRich: false);
        var hurt = Harmony.For(Tunes.Major, ["I", "iv", "V", "I"], isRich: false);

        Assert.Equal((9, Quality.Minor), (Harmony.At(chords, 24, Tunes.Major).Root, Harmony.At(chords, 24, Tunes.Major).Quality));
        Assert.DoesNotContain(hurt, c => c.Quality == Quality.Minor && c.Root == 0);
    }

    [Fact]
    public void A_dominant_on_the_way_goes_where_it_leads()
    {
        // F sharp over the second bar of a tune in C: only a D major chord holds it
        var tune = Tunes.Of(4, 0, false, 4, "64@0+16 66@16+8 69@24+8 67@32+16 64@48+16");
        var chords = Harmony.For(tune, null, isRich: false);
        var at = chords.ToList().FindIndex(c => c.Root == 2 && c.Quality == Quality.Major);

        Assert.True(at >= 0);
        Assert.Equal(7, chords[at + 1].Root);
    }
}
