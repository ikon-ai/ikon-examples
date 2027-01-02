/// <summary>The eight pads of a phone. Whatever is pressed fits the chord that sounds.</summary>
public static class Pads
{
    public const int Count = 8;

    /// <summary>A pad of the chord player sounds as three notes at once. The others leave the rest at 0.</summary>
    public const int NotesPerPad = 3;

    private static readonly Drum[] Drums = [Drum.Kick, Drum.Snare, Drum.Hat, Drum.Open, Drum.Tom, Drum.Floor, Drum.Clap, Drum.Crash];

    /// <summary>For one bar: for each player eight pads of three notes.</summary>
    public static IEnumerable<byte> For(Chord chord, Tune tune, Plan plan)
    {
        foreach (var player in Enum.GetValues<Player>())
        {
            for (var pad = 0; pad < Count; pad++)
            {
                var notes = player == Player.Drums ? [(int)Drums[pad], 0, 0] : NotesOf(player, pad, chord, tune, plan.SoundOf(player));

                foreach (var note in notes)
                {
                    yield return (byte)note;
                }
            }
        }
    }

    private static int[] NotesOf(Player player, int pad, Chord chord, Tune tune, Sound sound)
    {
        var scale = Scale.Of(tune.Tonic, tune.IsMinor);
        // A note just above one of the chord rubs against it, so it has no pad
        var good = scale.Where(s => !chord.Tones.Any(t => (t + 1) % 12 == s)).Union(chord.Tones).ToHashSet();
        var from = player == Player.Bass ? 28 : sound.Middle - 7;
        var pitches = Enumerable.Range(from, 48).Where(p => (player == Player.Chords ? chord.Tones.Contains(p % 12) : good.Contains(p % 12))).ToList();
        return player == Player.Chords ? [pitches[pad], pitches[pad + 1], pitches[pad + 2]] : [pitches[pad], 0, 0];
    }
}
