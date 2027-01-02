/// <summary>Walks from chord to chord. Every line starts a chord on its root, so the chord is easy to hear.</summary>
public static class Bassist
{
    private const int Lowest = 28;
    private const int Highest = 50;

    /// <summary>One chord of the tune, as notes with places in sixteenths from the start of the tune.</summary>
    /// <param name="last">The pitch before this chord, so that the line does not jump.</param>
    /// <param name="next">The chord after this one.</param>
    public static List<Note> Under(Chord chord, Chord next, Style style, int[] scale, int last)
    {
        var bar = style.Meter * Tune.StepsPerBeat;
        var root = Near(chord.Root, last);
        var fifth = root + 7 <= Highest ? Up(root, chord.Fifth) : Down(root, chord.Fifth);
        var third = Up(root, chord.Third) <= Highest ? Up(root, chord.Third) : Down(root, chord.Third);
        var high = root + 12 <= Highest + 5 ? root + 12 : root - 12 >= Lowest ? root - 12 : root;
        var ahead = Near(next.Root, root);
        var notes = new List<Note>();

        for (var from = 0; from < chord.Long; from += bar)
        {
            var steps = Math.Min(bar, chord.Long - from);
            var isLast = from + steps >= chord.Long;
            var isHalf = steps < bar;

            void Play(int at, int length, int pitch, double loud = 0.8)
            {
                if (at < steps)
                {
                    notes.Add(new Note(chord.At + from + at, Math.Min(length, steps - at), pitch, loud));
                }
            }

            // The last note before a new chord leads to it from the side it comes from
            var approach = !isLast ? fifth : ahead == root ? fifth : ahead + (ahead > root ? -1 : 1) is var close && scale.Contains(Scale.Mod(close, 12)) ? close : ahead + (ahead > root ? -1 : 1);

            switch (style.Bass)
            {
                case BassLine.Walking when isHalf:
                    Play(0, 4, root, 0.85);
                    Play(4, 4, approach, 0.72);
                    break;

                case BassLine.Walking:
                    Play(0, 4, root, 0.88);
                    Play(4, 4, third, 0.72);
                    Play(8, 4, fifth, 0.8);
                    Play(12, 4, approach, 0.72);
                    break;

                case BassLine.Bossa:
                    Play(0, 6, root, 0.88);
                    Play(6, 2, isHalf ? root : fifth, 0.62);
                    Play(8, 6, fifth, 0.8);
                    Play(14, 2, isLast ? ahead : root, 0.62);
                    break;

                case BassLine.Two:
                    Play(0, 6, root, 0.88);
                    Play(8, isLast ? 4 : 6, fifth, 0.76);

                    if (isLast && ahead != root && !isHalf)
                    {
                        Play(12, 4, approach, 0.66);
                    }

                    break;

                case BassLine.Octaves:
                    for (var at = 0; at < steps; at += 2)
                    {
                        Play(at, at % 4 == 0 ? 2 : 1, at % 4 == 0 ? (at == 12 && isLast ? fifth : root) : (at == 12 + 2 && isLast ? fifth : high), at % 4 == 0 ? 0.88 : 0.7);
                    }

                    break;

                case BassLine.Drop:
                    Play(0, 3, root, 0.85);
                    Play(6, 2, third, 0.7);
                    Play(8, 3, fifth, 0.85);
                    Play(12, 2, isLast ? approach : root, 0.7);
                    break;

                case BassLine.Funk:
                    Play(0, 2, root, 0.95);
                    Play(3, 1, root, 0.6);
                    Play(6, 1, high, 0.75);
                    Play(7, 1, root, 0.5);
                    Play(10, 2, fifth, 0.82);
                    Play(13, 1, third, 0.55);
                    Play(14, 2, isLast ? approach : root, 0.72);
                    break;

                case BassLine.Waltz:
                    Play(0, from % (bar * 2) == 0 ? 8 : 6, from % (bar * 2) == 0 ? root : fifth, 0.85);

                    if (isLast && ahead != root)
                    {
                        Play(8, 4, approach, 0.55);
                    }

                    break;

                default:
                    Play(0, isHalf ? 8 : steps - 4, root, 0.8);
                    Play(steps - 4, 4, isHalf ? root : fifth, 0.55);
                    break;
            }
        }

        // Two notes may not sound at once on one string
        for (var i = 0; i + 1 < notes.Count; i++)
        {
            notes[i] = notes[i] with { Long = Math.Min(notes[i].Long, notes[i + 1].At - notes[i].At) };
        }

        return notes;
    }

    private static int Near(int note, int last)
    {
        var pitch = last + Scale.Mod(note - last + 6, 12) - 6;
        return Scale.Into(pitch, Lowest, Highest - 5);
    }

    private static int Up(int from, int note) => from + Scale.Mod(note - from, 12);

    private static int Down(int from, int note) => from - Scale.Mod(from - note, 12) is var pitch && pitch >= Lowest ? pitch : Up(from, note);
}
