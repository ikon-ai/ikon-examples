/// <summary>Writes for the players who are not the bass or the drums: chords, a second voice and answers.</summary>
public static class Voices
{
    /// <summary>For each chord the notes a player holds, moving as little as possible from one chord to the next.</summary>
    public static IReadOnlyList<int[]> Lead(IReadOnlyList<Chord> chords, int middle)
    {
        var all = new List<int[]>();
        int[]? before = null;

        foreach (var chord in chords)
        {
            // Four notes for every chord: with a triad, one of them comes twice
            var tones = chord.Tones.Count == 4 ? chord.Tones.ToArray() : [chord.Root, chord.Third, chord.Fifth, chord.Root];
            var ways = new List<int[]>();

            for (var turn = 0; turn < 4; turn++)
            {
                for (var low = middle - 14; low <= middle + 2; low++)
                {
                    if (Scale.Mod(low, 12) != tones[turn])
                    {
                        continue;
                    }

                    var close = Stack(low, [tones[(turn + 1) % 4], tones[(turn + 2) % 4], tones[(turn + 3) % 4]]);
                    ways.Add(close);
                    // The second lowest note an octave up opens the chord
                    ways.Add([.. new[] { close[0], close[2], close[3], close[1] + 12 }.Order()]);
                }
            }

            var last = before;
            var best = ways.Where(w => w.Distinct().Count() == 4).MinBy(w =>
            {
                var away = Math.Abs(w.Average() - middle);
                var moves = last == null ? 0 : w.Zip(last, (a, b) => Math.Abs(a - b)).Sum();
                // Two low notes close together sound muddy
                var mud = (w[1] - w[0] < 3 ? 4 : 0) + (w[0] < 48 && w[1] - w[0] < 5 ? 4 : 0);
                return moves + away * 1.2 + mud + (w[3] - w[0] > 19 ? 5 : 0);
            })!;
            all.Add(best);
            before = best;
        }

        return all;
    }

    private static int[] Stack(int low, int[] above)
    {
        var pitches = new List<int> { low };

        foreach (var tone in above)
        {
            pitches.Add(pitches[^1] + (Scale.Mod(tone - pitches[^1], 12) is var up and > 0 ? up : 12));
        }

        return [.. pitches];
    }

    /// <summary>A second voice below the tune, in thirds and sixths where the chord allows it.</summary>
    /// <param name="tune">The tune as it sounds, with places from 0.</param>
    public static List<Note> Second(IReadOnlyList<Note> tune, IReadOnlyList<Chord> chords, Tune about, Sound sound)
    {
        var scale = Scale.Of(about.Tonic, about.IsMinor);
        var voice = new List<Note>();
        var (last, lastAbove) = (0, 0);

        foreach (var note in tune)
        {
            var chord = Harmony.At(chords, note.At, about);
            var isStrong = note.At % 8 == 0 || note.Long >= 6;
            var best = (Cost: double.MaxValue, Pitch: note.Pitch - 4);

            for (var pitch = note.Pitch - 12; pitch <= note.Pitch - 3; pitch++)
            {
                var tone = Scale.Mod(pitch, 12);
                var inChord = chord.Tones.Contains(tone);

                if (!inChord && !scale.Contains(tone))
                {
                    continue;
                }

                var apart = note.Pitch - pitch;
                var cost = apart switch { 3 or 4 => 0, 8 or 9 => 0.4, 5 => 1.2, 7 => 1.6, 12 => 3, _ => 4.0 };
                cost += inChord ? 0 : isStrong ? 3 : 0.6;

                if (last > 0)
                {
                    cost += Math.Max(0, Math.Abs(pitch - last) - 2) * 0.35;
                    // Two voices that move together in fifths or octaves melt into one
                    cost += apart == lastAbove && apart is 7 or 12 && pitch != last ? 3 : 0;
                }

                if (cost < best.Cost)
                {
                    best = (cost, pitch);
                }
            }

            (last, lastAbove) = (best.Pitch, note.Pitch - best.Pitch);
            voice.Add(note with { Pitch = best.Pitch, Loud = note.Loud * 0.8 });
        }

        return Fit(voice, sound);
    }

    /// <summary>Short answers in the rests and long notes of the tune, on notes of the chord.</summary>
    public static List<Note> Answers(IReadOnlyList<Note> tune, IReadOnlyList<Chord> chords, Tune about, Sound sound)
    {
        var answers = new List<Note>();
        var last = sound.Middle;

        for (var i = 0; i < tune.Count; i++)
        {
            var free = tune[i].At + Math.Min(tune[i].Long, 4);
            var next = i + 1 < tune.Count ? tune[i + 1].At : about.Steps;
            free += free % 2;

            if (next - free < 6)
            {
                continue;
            }

            int[] places = next - free >= 10 ? [0, 2, 4, 6] : [0, 2];

            for (var p = 0; p < places.Length; p++)
            {
                var at = free + places[p];
                var chord = Harmony.At(chords, at, about);
                // Up, up, up and back
                last = Scale.Nearest(last + (p == places.Length - 1 ? -3 : 3), chord.Tones);
                var isEnd = p == places.Length - 1;
                answers.Add(new Note(at, isEnd ? Math.Min(4, next - at) : 2, last, isEnd ? 0.62 : 0.55));
            }

            last = sound.Middle + (last - sound.Middle) / 2;
        }

        return Fit(answers, sound);
    }

    /// <summary>Soft long notes that hold the chords together: the third, moving on to the nearest one.</summary>
    public static List<Note> Held(IReadOnlyList<Chord> chords, Sound sound, double loud)
    {
        var last = sound.Middle - 3;
        var held = new List<Note>();

        foreach (var chord in chords)
        {
            var guide = chord.Tones.Count == 4 ? new[] { chord.Third, chord.Tones[3] } : [chord.Third, chord.Fifth];
            last = Scale.Into(Scale.Nearest(last, guide), Math.Max(sound.Lowest, sound.Middle - 9), sound.Middle + 5);
            held.Add(new Note(chord.At, chord.Long, last, loud));
        }

        return held;
    }

    /// <summary>Moves a whole line by octaves to where the instrument sounds best, then single notes that are still outside.</summary>
    public static List<Note> Fit(IReadOnlyList<Note> notes, Sound sound)
    {
        if (notes.Count == 0)
        {
            return [];
        }

        var middle = notes.Sum(n => (double)n.Pitch * n.Long) / notes.Sum(n => n.Long);
        var shift = (int)Math.Round((sound.Middle - middle) / 12) * 12;
        return [.. notes.Select(n => n with { Pitch = Scale.Into(n.Pitch + shift, sound.Lowest, sound.Highest) })];
    }

    /// <summary>Notes for a rhythm that has none: steps of the scale that land on the chord when it matters.</summary>
    public static IReadOnlyList<Note> Sing(Tune tune, IReadOnlyList<Chord> chords)
    {
        var scale = Scale.Of(tune.Tonic, tune.IsMinor);
        var last = 67;
        var up = 1;
        return [.. tune.Notes.Select((note, i) =>
        {
            var chord = Harmony.At(chords, note.At, tune);
            var isLast = i == tune.Notes.Count - 1;

            if (isLast)
            {
                last = Scale.Nearest(last, [tune.Tonic]);
            }
            else if (Scale.Mod(note.At, 8) == 0 || note.Long >= 6)
            {
                last = Scale.Nearest(last + up, chord.Tones);
            }
            else
            {
                last = up > 0 ? Next(last, scale, 1) : Next(last, scale, -1);
            }

            up = last > 74 ? -1 : last < 63 ? 1 : i % 3 == 2 ? -up : up;
            return note with { Pitch = last };
        })];
    }

    private static int Next(int pitch, int[] scale, int way)
    {
        do
        {
            pitch += way;
        }
        while (!scale.Contains(Scale.Mod(pitch, 12)));

        return pitch;
    }
}
