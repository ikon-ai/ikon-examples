public enum Quality
{
    Major,
    Minor,
    Diminished,
}

/// <summary>A chord from a place in the tune to the next one.</summary>
/// <param name="At">The sixteenth at which it begins.</param>
/// <param name="Root">0 for C to 11 for B.</param>
/// <param name="Seventh">Semitones from the root to the fourth note of the chord, or 0 when it has three.</param>
public sealed record Chord(int At, int Long, int Root, Quality Quality, int Seventh = 0)
{
    public int Third => (Root + (Quality == Quality.Major ? 4 : 3)) % 12;

    public int Fifth => (Root + (Quality == Quality.Diminished ? 6 : 7)) % 12;

    public IReadOnlyList<int> Tones => Seventh > 0 ? [Root, Third, Fifth, (Root + Seventh) % 12] : [Root, Third, Fifth];

    public string NameIn(Tune tune) => Scale.NameOf(Root, tune.Tonic, tune.IsMinor) + (Quality, Seventh) switch
    {
        (Quality.Major, 0) => "",
        (Quality.Major, 10) => "7",
        (Quality.Major, _) => "maj7",
        (Quality.Minor, 0) => "m",
        (Quality.Minor, _) => "m7",
        (_, 0) => "dim",
        (_, _) => "m7♭5",
    };
}

/// <summary>Finds chords that fit a tune.</summary>
public static class Harmony
{
    /// <summary>A chord of a key, by its place in the scale.</summary>
    /// <param name="Cost">How unusual it is. Lower is more at home.</param>
    /// <param name="Leads">For a chord that wants to go on: semitones above the tonic of the chord after it, or -1.</param>
    private sealed record Kind(string Name, int Above, Quality Quality, double Cost, int Seventh, int Leads = -1);

    private static readonly Kind[] InMajor =
    [
        new("I", 0, Quality.Major, 0, 11), new("ii", 2, Quality.Minor, 0.2, 10), new("iii", 4, Quality.Minor, 0.45, 10), new("IV", 5, Quality.Major, 0.08, 11),
        new("V", 7, Quality.Major, 0.08, 10), new("vi", 9, Quality.Minor, 0.12, 10), new("II", 2, Quality.Major, 0.8, 10, 7), new("III", 4, Quality.Major, 0.75, 10, 9),
        new("VI", 9, Quality.Major, 0.85, 10, 2), new("iv", 5, Quality.Minor, 0.95, 10, 0), new("bVII", 10, Quality.Major, 0.85, 10),
    ];

    private static readonly Kind[] InMinor =
    [
        new("i", 0, Quality.Minor, 0, 10), new("iio", 2, Quality.Diminished, 0.6, 10, 7), new("III", 3, Quality.Major, 0.2, 11), new("iv", 5, Quality.Minor, 0.08, 10),
        new("V", 7, Quality.Major, 0.12, 10), new("v", 7, Quality.Minor, 0.45, 10), new("VI", 8, Quality.Major, 0.12, 11), new("VII", 10, Quality.Major, 0.2, 10),
    ];

    private const double FitWeight = 3.2;

    /// <summary>An AI's chord may be this much worse for the tune than the best one.</summary>
    private const double Tolerance = 0.9;

    /// <summary>The names of the chords that may be asked for in this kind of key.</summary>
    public static IReadOnlyList<string> NamesIn(bool isMinor) => [.. (isMinor ? InMinor : InMajor).Select(k => k.Name)];

    /// <summary>The chord that sounds at a step of the tune. Steps before the first bar belong to the end.</summary>
    public static Chord At(IReadOnlyList<Chord> chords, int step, Tune tune)
    {
        var at = Scale.Mod(step, tune.Steps);
        return chords.Last(c => c.At <= at);
    }

    /// <summary>The chords for a tune: one for a bar, or two where the tune needs them.</summary>
    /// <param name="wishes">Chord names bar by bar. One that does not fit the tune is not used.</param>
    /// <param name="isRich">Adds the fourth note to the chords.</param>
    public static IReadOnlyList<Chord> For(Tune tune, IReadOnlyList<string>? wishes, bool isRich)
    {
        var kinds = tune.IsMinor ? InMinor : InMajor;
        var perBar = tune.Meter == 4 ? 2 : 1;
        var slot = tune.StepsPerBar / perBar;
        var slots = tune.Steps / slot;
        var fits = Enumerable.Range(0, slots).Select(s => kinds.Select(k => FitWeight * Misfit(tune, k, s * slot, slot)).ToArray()).ToArray();
        var wished = Wishes(tune, kinds, wishes, fits, perBar);

        var costs = new double[slots, kinds.Length];
        var back = new int[slots, kinds.Length];
        var endsAtHome = tune.Notes.Count > 0 && Scale.Mod(tune.Notes[^1].Pitch, 12) == tune.Tonic;

        for (var s = 0; s < slots; s++)
        {
            for (var k = 0; k < kinds.Length; k++)
            {
                var kind = kinds[k];
                var here = kind.Cost + fits[s][k];

                if (wished[s / perBar] is { } wish)
                {
                    here += wish == k ? -4 : 0;
                }

                if (s == 0)
                {
                    costs[s, k] = here + (kind.Above == 0 ? 0 : 0.7);
                    continue;
                }

                var best = double.MaxValue;

                for (var b = 0; b < kinds.Length; b++)
                {
                    var cost = costs[s - 1, b] + Step(kinds[b], kind, isMiddle: s % perBar != 0);

                    if (cost < best)
                    {
                        (best, back[s, k]) = (cost, b);
                    }
                }

                costs[s, k] = best + here;

                if (s == slots - 1)
                {
                    costs[s, k] += endsAtHome ? (kind.Above == 0 ? -0.8 : 0) : kind.Above == 7 ? -0.5 : 0;
                }
            }
        }

        var path = new int[slots];
        path[^1] = Enumerable.Range(0, kinds.Length).MinBy(k => costs[slots - 1, k]);

        for (var s = slots - 1; s > 0; s--)
        {
            path[s - 1] = back[s, path[s]];
        }

        var chords = new List<Chord>();

        for (var s = 0; s < slots; s++)
        {
            var kind = kinds[path[s]];

            if (s % perBar != 0 && path[s] == path[s - 1])
            {
                chords[^1] = chords[^1] with { Long = chords[^1].Long + slot };
                continue;
            }

            chords.Add(new Chord(s * slot, slot, (tune.Tonic + kind.Above) % 12, kind.Quality, isRich || kind.Leads >= 0 && kind.Quality == Quality.Major ? kind.Seventh : 0));
        }

        return chords;
    }

    /// <summary>For each bar the wished chord, or null where there is none or it would hurt the tune.</summary>
    private static int?[] Wishes(Tune tune, Kind[] kinds, IReadOnlyList<string>? wishes, double[][] fits, int perBar)
    {
        var wished = new int?[tune.Bars];

        if (wishes is not { Count: > 0 })
        {
            return wished;
        }

        for (var bar = 0; bar < tune.Bars; bar++)
        {
            var k = Array.FindIndex(kinds, kind => kind.Name == wishes[bar % wishes.Count]);
            var slots = Enumerable.Range(bar * perBar, perBar).ToList();

            if (k >= 0 && slots.Average(s => fits[s][k]) <= slots.Average(s => fits[s].Min()) + Tolerance)
            {
                wished[bar] = k;
            }
        }

        return wished;
    }

    /// <summary>0 when every note belongs to the chord, up to 1 when none does.</summary>
    private static double Misfit(Tune tune, Kind kind, int from, int steps)
    {
        var chord = new Chord(0, 0, (tune.Tonic + kind.Above) % 12, kind.Quality, kind.Seventh);
        var (sum, weight) = (0.0, 0.0);

        foreach (var note in tune.Notes)
        {
            var at = Scale.Mod(note.At, tune.Steps);
            var over = Math.Min(at + note.Long, from + steps) - Math.Max(at, from);

            if (over <= 0)
            {
                continue;
            }

            var w = Math.Pow(over, 0.8) * (at >= from && (at - from) % 8 == 0 ? 1.5 : 1);
            var tone = Scale.Mod(note.Pitch, 12);
            var isAbove = chord.Tones.Take(3).Any(t => (t + 1) % 12 == tone);
            sum += w * (chord.Tones.Take(3).Contains(tone) ? 0 : tone == chord.Tones[3] ? 0.35 : isAbove ? 1 : 0.6);
            weight += w;
        }

        // A bar without notes takes any chord
        return weight > 0 ? sum / weight : 0;
    }

    private static double Step(Kind from, Kind to, bool isMiddle)
    {
        if (from == to)
        {
            return isMiddle ? 0 : 0.32;
        }

        var cost = isMiddle ? 0.62 : 0;

        if (from.Leads >= 0)
        {
            return cost + (to.Above == from.Leads ? -0.45 : 1.6);
        }

        var up = Scale.Mod(to.Above - from.Above, 12);
        cost += up switch
        {
            5 => -0.18,
            7 => 0.02,
            2 or 10 => 0.04,
            8 or 9 => 0,
            3 or 4 => 0.14,
            _ => 0.4,
        };

        // Going back from the fifth chord to the second or fourth sounds undecided
        return from.Above == 7 && to.Above is 2 or 5 ? cost + 0.25 : cost;
    }
}
