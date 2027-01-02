/// <summary>What the pen did with some lines that a browser sent.</summary>
public enum Taken
{
    /// <summary>They follow lines that nobody else has seen, or the last of the checked ones.</summary>
    New,

    /// <summary>They take the place of checked lines, which the others must not see any more.</summary>
    Back,

    /// <summary>The page counted lines that aren't here, because they were refused a moment before. Nothing was taken.</summary>
    Unknown,

    /// <summary>The signature has no room for them. Nothing was taken.</summary>
    Full,
}

/// <summary>
/// The lines that somebody draws, and how many of them were checked. Only checked lines leave it for the others. Several threads use it, so each step
/// is done under one lock.
/// </summary>
/// <param name="kept">The lines that were checked before.</param>
public sealed class Drawing(IReadOnlyList<Stroke> kept)
{
    private readonly Lock _gate = new();
    private readonly List<Stroke> _lines = [.. kept];
    private int _checked = kept.Count;

    // How many of the lines the others have, as they are here
    private int _seen = kept.Count;
    private bool _isBack;

    /// <summary>What the others may see now.</summary>
    /// <param name="Ink">All checked lines.</param>
    /// <param name="From">How many of them the others have already.</param>
    /// <param name="Added">The checked lines after those.</param>
    /// <param name="IsBack">Lines that the others had were taken back.</param>
    /// <param name="IsWhole">Every line that was judged is still there.</param>
    public sealed record Checked(byte[] Ink, int From, byte[] Added, bool IsBack, bool IsWhole);

    public IReadOnlyList<Stroke> Lines
    {
        get
        {
            lock (_gate)
            {
                return [.. _lines];
            }
        }
    }

    /// <param name="from">How many of the lines stay. The new ones take the place of the others.</param>
    public Taken Take(int from, IReadOnlyList<Stroke> lines)
    {
        lock (_gate)
        {
            if (from < 0 || from > _lines.Count)
            {
                return Taken.Unknown;
            }

            if (from + lines.Count > Ink.MostStrokes || _lines.Take(from).Concat(lines).Sum(s => s.Points.Count) > Ink.MostPoints)
            {
                return Taken.Full;
            }

            _lines.RemoveRange(from, _lines.Count - from);
            _lines.AddRange(lines);
            _isBack |= from < _seen;
            _seen = Math.Min(_seen, from);

            if (from >= _checked)
            {
                return Taken.New;
            }

            _checked = from;
            return Taken.Back;
        }
    }

    /// <summary>Lets the others see the lines that were found fine, as far as they are still there.</summary>
    /// <param name="judged">The lines as they were when somebody looked at them. Empty after lines were only taken back.</param>
    /// <param name="keep">Keeps the result. No line changes meanwhile, and when it throws, nothing counts as seen.</param>
    public Checked Keep(IReadOnlyList<Stroke> judged, Action<Checked> keep)
    {
        lock (_gate)
        {
            var same = judged.Zip(_lines).TakeWhile(p => ReferenceEquals(p.First, p.Second)).Count();
            var count = Math.Max(_checked, same);
            var result = new Checked(Ink.Write(_lines.Take(count)), _seen, Ink.Write(_lines.Take(count).Skip(_seen)), _isBack, same == judged.Count);
            keep(result);
            (_checked, _seen, _isBack) = (count, count, false);
            return result;
        }
    }

    /// <summary>Drops every line that wasn't checked.</summary>
    /// <returns>How many lines are left.</returns>
    public int Refuse()
    {
        lock (_gate)
        {
            _lines.RemoveRange(_checked, _lines.Count - _checked);
            return _checked;
        }
    }
}
