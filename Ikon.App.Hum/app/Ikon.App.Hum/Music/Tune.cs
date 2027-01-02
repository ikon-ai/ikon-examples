/// <summary>The five players of the band. The numbers travel to the browser, so new players go last.</summary>
public enum Player
{
    Drums,
    Bass,
    Chords,
    Horn,
    Reed,
}

/// <summary>A note of a tune. Places and lengths are counted in sixteenth notes from the first bar line.</summary>
/// <param name="At">Before 0 for a note that leads into the first bar.</param>
/// <param name="Pitch">60 is middle C.</param>
/// <param name="Loud">0 to 1.</param>
public sealed record Note(int At, int Long, int Pitch, double Loud = 0.8);

/// <summary>What somebody hummed, as notes. It has no sound of its own.</summary>
/// <param name="Tempo">Beats a minute.</param>
/// <param name="Meter">Beats in a bar: 3 or 4.</param>
/// <param name="Tonic">The home note, 0 for C to 11 for B.</param>
/// <param name="IsTapped">It was knocked on a table, so the band has to find the notes.</param>
public sealed record Tune(double Tempo, int Meter, int Tonic, bool IsMinor, int Bars, bool IsSwung, bool IsTapped, IReadOnlyList<Note> Notes)
{
    public const int StepsPerBeat = 4;

    public int StepsPerBar => Meter * StepsPerBeat;

    public int Steps => Bars * StepsPerBar;
}

/// <summary>What may be a tune, and the ways to change one.</summary>
public static class TuneRules
{
    public const double Slowest = 50;
    public const double Fastest = 200;
    public const int MostNotes = 200;
    public const int LowestPitch = 24;
    public const int HighestPitch = 108;

    private static readonly int[] Lengths = [2, 4, 8, 16];

    /// <summary>Brings a tune from a browser within the rules, or gives null when it is none.</summary>
    public static Tune? Check(Tune tune)
    {
        if (tune.Notes.Count is 0 or > MostNotes || !double.IsFinite(tune.Tempo) || tune.Meter is not (3 or 4) || !Lengths.Contains(tune.Bars))
        {
            return null;
        }

        var notes = CheckNotes(tune.Notes, -tune.StepsPerBar + 1, tune.Steps - 1, tune.Steps);
        return notes.Count == 0 ? null : tune with { Tempo = Math.Clamp(tune.Tempo, Slowest, Fastest), Tonic = Scale.Mod(tune.Tonic, 12), Notes = notes };
    }

    /// <summary>Notes in order, one at a time.</summary>
    public static IReadOnlyList<Note> CheckNotes(IEnumerable<Note> notes, int first, int last, int longest)
    {
        var good = new List<Note>();

        foreach (var note in notes.Where(n => n.At >= first && n.At <= last && n.Long > 0).OrderBy(n => n.At))
        {
            if (good.Count > 0)
            {
                var before = good[^1];

                if (before.At == note.At)
                {
                    continue;
                }

                good[^1] = before with { Long = Math.Min(before.Long, note.At - before.At) };
            }

            var loud = double.IsFinite(note.Loud) ? Math.Clamp(note.Loud, 0.2, 1) : 0.8;
            good.Add(note with { Long = Math.Min(note.Long, longest), Pitch = Math.Clamp(note.Pitch, LowestPitch, HighestPitch), Loud = loud });
        }

        return good;
    }

    /// <summary>Moves one note by steps of the scale, and gives the tune unchanged when there is no such note.</summary>
    public static Tune Move(Tune tune, int index, int pitch)
    {
        if (index < 0 || index >= tune.Notes.Count)
        {
            return tune;
        }

        var notes = tune.Notes.ToArray();
        notes[index] = notes[index] with { Pitch = Math.Clamp(pitch, LowestPitch, HighestPitch) };
        return tune with { Notes = notes };
    }

    /// <summary>Takes one note away. The one before it rings on.</summary>
    public static Tune Drop(Tune tune, int index)
    {
        if (index < 0 || index >= tune.Notes.Count || tune.Notes.Count <= 1)
        {
            return tune;
        }

        var notes = tune.Notes.ToList();

        if (index > 0 && notes[index - 1].At + notes[index - 1].Long == notes[index].At)
        {
            notes[index - 1] = notes[index - 1] with { Long = notes[index - 1].Long + notes[index].Long };
        }

        notes.RemoveAt(index);
        return tune with { Notes = notes };
    }

    /// <summary>The same tune in major or in minor: the third, the sixth and the seventh note of the scale move.</summary>
    public static Tune Recolour(Tune tune, bool isMinor)
    {
        if (tune.IsMinor == isMinor)
        {
            return tune;
        }

        int Move(int pitch) => (Scale.Mod(pitch - tune.Tonic, 12), isMinor) switch
        {
            (4 or 9 or 11, true) => pitch - 1,
            (3 or 8 or 10, false) => pitch + 1,
            _ => pitch,
        };

        return tune with { IsMinor = isMinor, Notes = [.. tune.Notes.Select(n => n with { Pitch = Move(n.Pitch) })] };
    }

    public static Tune Transpose(Tune tune, int semitones) =>
        tune with { Tonic = Scale.Mod(tune.Tonic + semitones, 12), Notes = [.. tune.Notes.Select(n => n with { Pitch = Math.Clamp(n.Pitch + semitones, LowestPitch, HighestPitch) })] };

    /// <summary>
    /// The same tune with another number of beats in a bar. From four to three, half a bar becomes a bar and its first beat gets
    /// twice as long. From three to four, the first beat of a bar gets twice as long.
    /// </summary>
    public static Tune Rebar(Tune tune, int meter)
    {
        if (tune.Meter == meter)
        {
            return tune;
        }

        // How long each beat of the old piece becomes, in new sixteenths for one old sixteenth
        var (piece, stretched) = meter == 3 ? (8, 4) : (12, 4);
        var grown = piece + stretched;

        int Place(int at)
        {
            var whole = (int)Math.Floor(at / (double)piece);
            var rest = at - whole * piece;
            return whole * grown + (rest < stretched ? rest * 2 : rest + stretched);
        }

        var bars = meter == 3 ? tune.Bars * 2 : tune.Bars;
        var tempo = Math.Clamp(tune.Tempo * grown / piece, Slowest, Fastest);
        var changed = new Tune(tempo, meter, tune.Tonic, tune.IsMinor, Math.Min(bars, Lengths[^1]), false, tune.IsTapped, []);
        var notes = tune.Notes.Select(n => n with { At = Place(n.At), Long = Place(n.At + n.Long) - Place(n.At) });
        return changed with { Notes = CheckNotes(notes, -changed.StepsPerBar + 1, changed.Steps - 1, changed.Steps) };
    }

    /// <summary>A second tune, sung over the band, brought to the scale. On a strong beat it goes to the nearest note of the chord.</summary>
    public static IReadOnlyList<Note> FitPart(IEnumerable<Note> notes, Tune tune, IReadOnlyList<Chord> chords)
    {
        var steps = tune.Steps;
        var around = notes.Select(n => n with { At = Scale.Mod(n.At, steps) }).GroupBy(n => n.At).Select(g => g.Last());
        var fitted = CheckNotes(around, 0, steps - 1, tune.StepsPerBar).Select(n =>
        {
            var pitch = Scale.Nearest(n.Pitch, Scale.Of(tune.Tonic, tune.IsMinor));

            if (n.At % 8 == 0 && n.Long >= 4)
            {
                var chord = Harmony.At(chords, n.At, tune);
                var near = Scale.Nearest(pitch, chord.Tones);
                pitch = Math.Abs(near - pitch) <= 2 ? near : pitch;
            }

            return n with { Pitch = pitch };
        });
        return [.. fitted];
    }
}
