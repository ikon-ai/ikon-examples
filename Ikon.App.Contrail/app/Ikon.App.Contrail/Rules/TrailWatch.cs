/// <summary>What a check should look at.</summary>
/// <param name="Whole">The trail up to then.</param>
/// <param name="Part">What was not checked before, which is small in a picture of the whole when somebody came from far away.</param>
/// <param name="To">The moment up to which this shows the trail.</param>
public sealed record TrailLook(IReadOnlyList<IReadOnlyList<Dot>> Whole, IReadOnlyList<IReadOnlyList<Dot>> Part, double To);

/// <summary>Decides what strangers see of one trail. A flight from place to place shows at once. As soon as a trail could be a drawing, its new part is held back until a check has found it fit.</summary>
public sealed class TrailWatch(Trail trail, Standing standing)
{
    private const double BetweenLooks = 20;

    // Degrees. Less than this is a way from one place to another
    private const float BendOfDrawing = 250;

    // Fewer new dots than this don't change what a drawing shows, unless the pilot has stopped drawing it
    private const int DotsOfChange = 6;

    // Seconds of a trail in one picture. A trail that was drawn before anybody came takes several
    private const double MostInPart = 90;
    private const double LeastInPart = 60;

    private readonly List<(double From, double To)> _released = [];
    private double _lookedAt = double.NegativeInfinity;
    private bool _isLooking;
    private bool _isBehind;

    // Everything up to here may be seen by all, unless something later is held
    private double _openTo = double.NegativeInfinity;

    // What is held back lies between these moments. The end is open while the pilot goes on drawing
    private (double From, double To)? _held;

    public bool IsHidden(double now) => now < standing.HiddenUntil;

    /// <summary>What the pilot draws now is held back, so the pages of strangers don't draw it.</summary>
    public bool IsHeld => _held is { To: double.PositiveInfinity };

    /// <summary>Follows the trail. Called often while there are strangers, and before one of them gets the trail.</summary>
    public void Watch(double now)
    {
        if (IsHidden(now))
        {
            (_held, _openTo) = (null, standing.HiddenUntil);
            _released.Clear();
            return;
        }

        var strokes = Open(now);

        if (strokes.Count == 0)
        {
            // Everything has faded
            (_held, _openTo) = (null, now);
            return;
        }

        var from = Trail.LastPiece(strokes);

        if (Trail.Bend(Trail.Parts(strokes, d => d.At >= from), double.NegativeInfinity) >= BendOfDrawing)
        {
            _held = (_held?.From ?? _openTo, double.PositiveInfinity);
            return;
        }

        if (IsHeld)
        {
            // The pilot has left the drawing, and the way since then is only a way
            _held = (_held!.Value.From, from);
            _released.Add((from, now));
        }
        else if (_held == null && Trail.Bend(strokes, _openTo) >= BendOfDrawing)
        {
            // Drawn before anybody was there to see it
            _held = (_openTo, from);
        }

        if (_held is { } held && held.From >= held.To)
        {
            _held = null;
        }

        if (_held == null)
        {
            _openTo = now;
        }
    }

    /// <summary>What there is to check now, or null.</summary>
    public TrailLook? Wish(double now)
    {
        Watch(now);

        if (_isLooking || _held is not { } held)
        {
            return null;
        }

        var whole = Open(now);
        var news = whole.SelectMany(s => s).Where(d => IsIn(held, d)).ToList();

        if (news.Count == 0 && !IsHeld)
        {
            // What was held back has faded before anybody could look at it
            _held = null;
            return null;
        }

        if (news.Count == 0 || (news.Count < DotsOfChange && now - news[^1].At < BetweenLooks) || (now - _lookedAt < BetweenLooks && !_isBehind) || !standing.TakeLook(now))
        {
            return null;
        }

        var end = Math.Min(now, held.To);
        var to = Math.Min(end, news[0].At + MostInPart);
        var part = Trail.Parts(whole, d => d.At >= Math.Min(to - LeastInPart, news[0].At) && d.At <= to);
        (_isLooking, _lookedAt, _isBehind) = (true, now, to < end);
        whole = Trail.Parts(whole, d => d.At <= to);
        return new TrailLook(whole, part.Count > 0 ? part : whole, to);
    }

    /// <param name="isFit">Null when the check could not be made. The part stays held back, and is looked at again later.</param>
    public void Answer(TrailLook look, bool? isFit, double now)
    {
        _isLooking = false;

        if (isFit == false)
        {
            standing.Refuse(now);
            Watch(now);
            return;
        }

        if (isFit == null)
        {
            _isBehind = false;
            return;
        }

        if (_held is not { } held)
        {
            return;
        }

        _released.Add((held.From, Math.Min(look.To, held.To)));
        _held = look.To < held.To ? (Math.Max(held.From, look.To), held.To) : null;
        _openTo = Math.Max(_openTo, look.To);
    }

    /// <summary>The strokes that strangers may see now.</summary>
    public IReadOnlyList<IReadOnlyList<Dot>> Seen(double now)
    {
        Watch(now);
        return IsHidden(now) ? [] : Trail.Parts(Open(now), d => _held is not { } held || !IsIn(held, d));
    }

    /// <summary>The strokes that strangers may see since the last call and whose pages did not draw them. Each begins where the seen part ended.</summary>
    public IReadOnlyList<IReadOnlyList<Dot>> TakeReleased(double now)
    {
        if (_released.Count == 0)
        {
            return [];
        }

        var strokes = Open(now);
        IReadOnlyList<IReadOnlyList<Dot>> all = [.. _released.SelectMany(r => Trail.Since(strokes, r.From, r.To))];
        _released.Clear();
        return all;
    }

    private static bool IsIn((double From, double To) held, Dot dot) => dot.At > held.From && dot.At < held.To;

    private IReadOnlyList<IReadOnlyList<Dot>> Open(double now) => Trail.Parts(trail.Strokes(now), d => d.At >= standing.HiddenUntil);
}
