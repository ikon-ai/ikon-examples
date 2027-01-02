using System.Numerics;

/// <summary>One piece of wood between two forks. Segment ids only grow, so a child's id is always above
/// its parent's.</summary>
public sealed class Segment
{
    public int Id { get; init; }

    /// <summary>The segment this one grows from; -1 for the foot of a trunk.</summary>
    public int Parent { get; init; }

    /// <summary>Which trunk it belongs to, from 0.</summary>
    public int Trunk { get; init; }

    /// <summary>0 for a trunk's own line, 1 for a branch off it, and so on.</summary>
    public int Order { get; init; }

    /// <summary>Where the foot of a trunk stands in the pot; unused for other segments.</summary>
    public Vector3 Foot { get; init; }

    /// <summary>Where it points when nothing weighs on it.</summary>
    public Vector3 Rest { get; set; }

    public float Length { get; set; }

    /// <summary>The length at which it stops and forks.</summary>
    public float Full { get; init; }

    public int Age { get; set; }

    /// <summary>Extra thickness grown because the segment was under strain.</summary>
    public float Support { get; set; }

    /// <summary>Days a pinched tip still stays as it is before it grows again.</summary>
    public int Pinched { get; set; }

    /// <summary>Days the wire still holds it; a wired segment does not sag.</summary>
    public int Wired { get; set; }

    /// <summary>Days it will still push out new shoots after a cut next to it.</summary>
    public int Budding { get; set; }

    /// <summary>Days in a row it has stood in deep shade.</summary>
    public int Shaded { get; set; }

    /// <summary>Days in a row it has gone without water.</summary>
    public int Dry { get; set; }

    public bool Forked { get; set; }
}

/// <summary>A segment as it stands now, with what physics made of it. Lengths are in centimetres, y is up.</summary>
/// <param name="Radius">Half its thickness at the base.</param>
/// <param name="Leaves">The size of its foliage pad, 0 for bare wood.</param>
/// <param name="Sag">Degrees its load pulls it down from where it would point.</param>
/// <param name="Load">Grams of wood and leaves it carries, itself included, wet when it rains.</param>
/// <param name="Strain">How close it is to giving way, 1 being the limit: a branch to snapping, a trunk's
/// foot to being pulled over by a lopsided crown.</param>
/// <param name="Light">The share of full light its tip gets, 0.2 to 1.</param>
/// <param name="Outside">Centimetres its tip is outside the shape; 0 inside.</param>
/// <param name="Near">Its tip is inside the shape but close to its edge, and still growing.</param>
public sealed record Limb(int Id, int Parent, int Trunk, Vector3 Base, Vector3 Tip, float Radius, float Leaves, float Sag, float Load, float Strain, float Light, float Outside, bool Near, bool Low, bool IsTip, bool Wired, bool Pinched, int Carries, int Age);

/// <summary>Something that happened to the tree, for a page to show: who did it, where, and what fell.</summary>
public sealed record Mark(int Stamp, string Who, string What, int Segment, Vector3 At, IReadOnlyList<Limb> Fallen);

/// <param name="Wind">0 for still air, 1 for a storm.</param>
/// <param name="Soil">How wet the soil is, 0 to 1. Under 0.35 the tree grows slowly, under 0.12 its tips die.</param>
/// <param name="Fog">0 for clear air, 1 for thick fog. Mist follows rain and comes on still mornings.</param>
public sealed record Weather(bool Raining, double Wind, double Soil, double Fog = 0);

/// <summary>A tree as it is kept between runs and shared with others.</summary>
public sealed record SavedTree(int Seed, int NextId, int Grown, int Day, int RainLeft, float Wind, float Soil, float Fog, int Fallen, List<SavedSegment> Segments);

public sealed record SavedSegment(int Id, int Parent, int Trunk, int Order, float[] Foot, float[] Rest, float Length, float Full, int Age, float Support, int Pinched, int Wired, int Budding, bool Forked);

public enum Work { All, Cutting, Wiring }

/// <summary>How close the tree is to the shape it is kept in, and what is about to go wrong.</summary>
/// <param name="Fill">The share of the shape that has foliage in it, 0 to 1.</param>
/// <param name="Lean">How far the foliage's centre is from the pot's, in centimetres.</param>
/// <param name="Near">Growing tips inside the shape but close to its edge, which will be outside soon.</param>
/// <param name="Heavy">Branches close to snapping, the worst first.</param>
/// <param name="Tipping">Feet of trunks being pulled over by a lopsided crown.</param>
/// <param name="Watch">Branches and feet of trunks that carry more than half of what they can, before any harm is done.</param>
public sealed record Shape(int Score, int Leaves, int Segments, int Trunks, double Fill, double Lean, double Height, IReadOnlyList<int> Outside, IReadOnlyList<int> Near, IReadOnlyList<int> Low, IReadOnlyList<int> Heavy, IReadOnlyList<int> Tipping, IReadOnlyList<int> Watch);

/// <summary>
/// A small living model of a bonsai with several trunks. Every day each tip grows by the light and
/// water it gets, forks when it is long enough, and thickens with what it carries. Wood and leaves have
/// weight, more in the rain: a branch sags under its load and snaps when the load is too much for its
/// thickness, unless a wire holds it. A trunk whose crown hangs to one side is pulled over a little
/// each day and falls in the end, unless its load is taken off or it has leaves enough to grow thicker
/// wood where it is strained. A tip in deep shade dies back, and a cut makes the wood beside it bud.
/// Left alone the tree also outgrows the shape it is kept in, a dome over the pot with bare trunks under it.
/// </summary>
public sealed class Bonsai
{
    /// <summary>The dome the foliage is kept in: its centre and its half-sizes, in centimetres.</summary>
    public static readonly Vector3 DomeCentre = new(0, 21, 0);
    public static readonly Vector3 DomeSize = new(25, 11, 25);

    public const float BareBelow = 8;
    public const int MaxSegments = 260;
    public const int EnoughLeaves = 18;
    public const float MaxBend = 30;
    public const int WireDays = 90;
    public const int PinchDays = 80;
    public const int StartDays = 350;
    public const string Time = "Time";

    /// <summary>The most segments one cut may take: a tree is kept by many small cuts, not by a few large ones.</summary>
    public const int MostInOneCut = 7;

    /// <summary>A tip this far outside the shape, in centimetres, is past bending back.</summary>
    public const float FarOutside = 2;

    private const float TipRadius = 0.14f;
    private const float WoodDensity = 0.75f;
    private const float PadGrams = 0.8f;
    private const float WetPad = 2.3f;
    private const float SagPerLoad = 0.03f;
    private const float SnapDegrees = 50;
    private const float MaxSag = 26;
    private const float RootHold = 135;
    private const float YoungRootHold = 60;
    private const float FallDegrees = 58;
    private const int ShadeDays = 30;
    private const int DroughtDays = 10;
    private const int Cells = 12;
    private const int PictureSize = 256;
    private const int PortraitSize = 512;
    private const int MarksKept = 16;

    private readonly object _gate = new();
    private readonly SortedDictionary<int, Segment> _segments = [];
    private readonly int _seed;
    private int _nextId;
    private int _nextStamp;
    private int _grown;
    private int _rainLeft;
    private float _wind;
    private float _soil = 0.6f;
    private float _fog;
    private List<Limb>? _posed;

    public Bonsai(int seed = 11, bool grown = true)
    {
        _seed = seed;
        Plant();

        for (var day = 0; grown && day < StartDays; day++)
        {
            GrowLocked(calm: true);
        }

        Settle();
        Marks.Clear();
        Day.Value = 1;
    }

    /// <summary>Counts every change, so a page draws the tree again.</summary>
    public Reactive<int> Revision { get; } = new(0);

    public Reactive<int> Day { get; } = new(1);

    public Reactive<string> Last { get; } = new("A young tree in its pot");

    /// <summary>How many trunks have fallen over since the tree was young.</summary>
    public Reactive<int> Fallen { get; } = new(0);

    public Reactive<Weather> Sky { get; } = new(new Weather(false, 0, 0.6));

    /// <summary>The newest things that happened to the tree, oldest first.</summary>
    public ReactiveList<Mark> Marks { get; } = new();

    /// <summary>A separate tree in the same state, which grows the same way from here.</summary>
    public Bonsai Copy()
    {
        lock (_gate)
        {
            var copy = new Bonsai(_seed, grown: false) { _nextId = _nextId, _grown = _grown, _rainLeft = _rainLeft, _wind = _wind, _soil = _soil, _fog = _fog };
            copy._segments.Clear();

            foreach (var s in _segments.Values)
            {
                copy._segments[s.Id] = new Segment
                {
                    Id = s.Id, Parent = s.Parent, Trunk = s.Trunk, Order = s.Order, Foot = s.Foot, Rest = s.Rest, Length = s.Length, Full = s.Full, Age = s.Age,
                    Support = s.Support, Pinched = s.Pinched, Wired = s.Wired, Budding = s.Budding, Shaded = s.Shaded, Dry = s.Dry, Forked = s.Forked,
                };
            }

            copy._posed = null;
            copy.Day.Value = Day.Value;
            copy.Last.Value = Last.Value;
            copy.Sky.Value = Sky.Value;
            copy.Fallen.Value = Fallen.Value;
            return copy;
        }
    }

    /// <summary>The tree as text, to keep or to share.</summary>
    public string Save()
    {
        lock (_gate)
        {
            return System.Text.Json.JsonSerializer.Serialize(new SavedTree(_seed, _nextId, _grown, Day.Value, _rainLeft, _wind, _soil, _fog, Fallen.Value,
                [.. _segments.Values.Select(s => new SavedSegment(s.Id, s.Parent, s.Trunk, s.Order, [s.Foot.X, s.Foot.Y, s.Foot.Z], [s.Rest.X, s.Rest.Y, s.Rest.Z], s.Length, s.Full, s.Age, s.Support, s.Pinched, s.Wired, s.Budding, s.Forked))]));
        }
    }

    /// <summary>A tree from what <see cref="Save"/> wrote. It grows on as the saved one would have.</summary>
    /// <exception cref="InvalidOperationException">The text is not a saved tree.</exception>
    public static Bonsai Load(string saved)
    {
        SavedTree? from;

        try
        {
            from = System.Text.Json.JsonSerializer.Deserialize<SavedTree>(saved);
        }
        catch (System.Text.Json.JsonException ex)
        {
            throw new InvalidOperationException($"That is not a saved tree: {ex.Message}");
        }

        if (from?.Segments is not { Count: > 0 })
        {
            throw new InvalidOperationException("That is not a saved tree: it has no wood");
        }

        var tree = new Bonsai(from.Seed, grown: false) { _nextId = from.NextId, _grown = from.Grown, _rainLeft = from.RainLeft, _wind = from.Wind, _soil = from.Soil, _fog = from.Fog };
        tree._segments.Clear();

        foreach (var s in from.Segments)
        {
            tree._segments[s.Id] = new Segment
            {
                Id = s.Id, Parent = s.Parent, Trunk = s.Trunk, Order = s.Order, Foot = new Vector3(s.Foot[0], s.Foot[1], s.Foot[2]), Rest = new Vector3(s.Rest[0], s.Rest[1], s.Rest[2]),
                Length = s.Length, Full = s.Full, Age = s.Age, Support = s.Support, Pinched = s.Pinched, Wired = s.Wired, Budding = s.Budding, Forked = s.Forked,
            };
        }

        tree._posed = null;
        tree.Day.Value = from.Day;
        tree.Fallen.Value = from.Fallen;
        tree.Sky.Value = new Weather(from.RainLeft > 0, from.Wind, from.Soil, from.Fog);
        return tree;
    }

    /// <summary>Becomes the tree that <paramref name="other"/> is: its wood, its weather and its day.</summary>
    public void Become(Bonsai other)
    {
        var saved = Load(other.Save());

        lock (_gate)
        {
            _segments.Clear();

            foreach (var s in saved._segments.Values)
            {
                _segments[s.Id] = s;
            }

            (_nextId, _grown, _rainLeft, _wind, _soil, _fog) = (saved._nextId, saved._grown, saved._rainLeft, saved._wind, saved._soil, saved._fog);
            _posed = null;
            Day.Value = saved.Day.Value;
            Fallen.Value = saved.Fallen.Value;
            Sky.Value = saved.Sky.Value;
            Last.Value = "A tree taken into this pot";
            Marks.Clear();
            Revision.Value++;
        }
    }

    /// <summary>Starts over with the young tree.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _segments.Clear();
            (_nextId, _grown, _rainLeft, _wind, _soil, _fog) = (0, 0, 0, 0, 0.6f, 0);
            Plant();

            for (var day = 0; day < StartDays; day++)
            {
                GrowLocked(calm: true);
            }

            Settle();
            Fallen.Value = 0;
            Day.Value = 1;
            Last.Value = "A young tree in its pot";
            Sky.Value = new Weather(false, 0, _soil);
            Marks.Clear();
            Revision.Value++;
        }
    }

    /// <summary>Every segment as it stands now, feet first.</summary>
    public IReadOnlyList<Limb> Limbs()
    {
        lock (_gate)
        {
            return Posed();
        }
    }

    /// <summary>One day: weather, growth by light and water, forks and buds, wood that thickens under
    /// strain, tips that die of shade or thirst, branches that snap, and trunks that lean or fall.</summary>
    public void Grow()
    {
        lock (_gate)
        {
            var events = GrowLocked(calm: false);
            Day.Value++;

            if (events.Count > 0)
            {
                Last.Value = $"Day {Day.Value}: {string.Join("; ", events)}";
            }

            Sky.Value = new Weather(_rainLeft > 0, _wind, _soil, _fog);
            Revision.Value++;
        }
    }

    /// <summary>Removes a segment and everything it carries. The wood it grew from buds for a few days.</summary>
    public string Cut(string who, int segment)
    {
        lock (_gate)
        {
            var target = Find(segment);

            if (target.Parent < 0)
            {
                throw new InvalidOperationException($"b{segment} is the foot of a trunk and cannot be cut; cut what grows from it");
            }

            var before = ShapeLocked().Score;
            var fallen = Remove(segment);
            _segments[target.Parent].Budding = 4;
            var done = $"Cut b{segment}{(fallen.Count > 1 ? $" and the {fallen.Count - 1} it carried" : "")}: {fallen.Count(limb => limb.Leaves > 0)} pads and {fallen[0].Load:0.#} g gone; shape {before} → {ShapeLocked().Score}";
            Done(who, "cut", segment, fallen[0].Base, done, fallen);
            return done;
        }
    }

    /// <summary>Stops a tip from growing for <see cref="PinchDays"/> days. It keeps its leaves.</summary>
    public string Pinch(string who, int segment)
    {
        lock (_gate)
        {
            var target = Find(segment);

            if (_segments.Values.Any(other => other.Parent == segment))
            {
                throw new InvalidOperationException($"b{segment} carries other wood; only a tip can be pinched");
            }

            target.Pinched = PinchDays;
            _posed = null;
            var done = $"Pinched b{segment}: it stays as it is for {PinchDays} days";
            Done(who, "pinch", segment, Posed().First(limb => limb.Id == segment).Tip, done, []);
            return done;
        }
    }

    /// <summary>Wires a segment and bends it with everything it carries: <paramref name="up"/> degrees
    /// raise it (negative lowers), <paramref name="turn"/> degrees swing it around the pot, seen from
    /// above, counter-clockwise. The wire holds it against its load for <see cref="WireDays"/> days.</summary>
    public string Bend(string who, int segment, double up, double turn)
    {
        lock (_gate)
        {
            var target = Find(segment);

            if (target.Parent < 0)
            {
                throw new InvalidOperationException($"b{segment} is the foot of a trunk, too thick to bend; bend what grows from it");
            }

            if (Math.Abs(up) > MaxBend || Math.Abs(turn) > MaxBend)
            {
                throw new InvalidOperationException($"Wood bends at most {MaxBend:0} degrees at a time; b{segment} would snap");
            }

            var before = ShapeLocked().Score;
            var side = Vector3.Cross(target.Rest, Vector3.UnitY);
            var raise = side.LengthSquared() > 1e-6f ? Quaternion.CreateFromAxisAngle(Vector3.Normalize(side), (float)(up * Math.PI / 180)) : Quaternion.Identity;
            var swing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(turn * Math.PI / 180));
            Turn(segment, swing * raise);
            target.Wired = WireDays;
            var done = $"Wired b{segment} and bent it {Math.Abs(up):0}° {(up < 0 ? "down" : "up")}{(Math.Abs(turn) >= 1 ? $" and {Math.Abs(turn):0}° around" : "")}; the wire carries its load for {WireDays} days; shape {before} → {ShapeLocked().Score}";
            Done(who, "bend", segment, Posed().First(limb => limb.Id == segment).Tip, done, []);
            return done;
        }
    }

    /// <summary>Waters the pot.</summary>
    public string Water(string who)
    {
        lock (_gate)
        {
            _soil = Math.Min(1, _soil + 0.45f);
            Sky.Value = new Weather(_rainLeft > 0, _wind, _soil, _fog);
            var done = $"Watered the pot; the soil is {_soil * 100:0}% wet";
            Done(who, "water", _segments.Keys.First(), Vector3.Zero, done, []);
            return done;
        }
    }

    public Shape Shape()
    {
        lock (_gate)
        {
            return ShapeLocked();
        }
    }

    /// <summary>The tree in words: its shape, the weather, and the segments that need a hand, with what each carries.</summary>
    /// <param name="work">Whose work to list: <see cref="Work.Cutting"/> leaves out what a wire mends,
    /// <see cref="Work.Wiring"/> what only a cut mends.</param>
    public string Survey(Work work = Work.All)
    {
        lock (_gate)
        {
            var shape = ShapeLocked();
            var limbs = Posed().ToDictionary(limb => limb.Id);
            var outside = shape.Outside.Where(id => work == Work.All || limbs[id].Outside >= FarOutside == (work == Work.Cutting)).ToList();
            var low = work == Work.Wiring ? [] : shape.Low;
            var heavy = work == Work.Cutting ? [] : shape.Heavy;
            var tipping = work == Work.Wiring ? [] : shape.Tipping;
            var text = new StringBuilder();
            text.AppendLine($"Day {Day.Value}. Shape {shape.Score} of 100. {shape.Leaves} foliage pads on {shape.Segments} segments, {shape.Trunks} trunks, {shape.Height:0} cm tall. The foliage fills {shape.Fill * 100:0}% of the shape and its centre is {shape.Lean:0} cm off the pot's.");
            text.AppendLine($"Weather: {(_rainLeft > 0 ? "raining, so the foliage is heavy with water" : "dry")}, wind {_wind * 100:0}%, soil {_soil * 100:0}% wet{(_soil < 0.35f ? " (too dry: the tree grows slowly and its tips die under 12%)" : "")}.");
            text.AppendLine($"The shape is a dome over the pot: {DomeSize.X:0} cm to every side and from {DomeCentre.Y - DomeSize.Y:0} to {DomeCentre.Y + DomeSize.Y:0} cm high, with bare trunks below {BareBelow:0} cm. Fewer than {EnoughLeaves} pads is too bare, and leaves are what lets the tree grow thicker wood where it is strained. Positions are x (right), height, z (towards you), from the pot's centre.");

            void List(string title, IEnumerable<int> ids)
            {
                var lines = ids.Take(12).Select(id => limbs[id]).Select(limb =>
                    $"  b{limb.Id}: tip at {limb.Tip.X:0},{limb.Tip.Y:0},{limb.Tip.Z:0}{(limb.Outside > 0 ? $", {limb.Outside:0.#} cm outside{(work == Work.Cutting ? "" : limb.Tip.Y > DomeCentre.Y ? ", bend it down" : ", bend it up")}" : "")}; carries {limb.Carries} more, {limb.Load:0.#} g, sags {limb.Sag:0}°, strain {limb.Strain * 100:0}%{(limb.Wired ? ", wired" : "")}"
                    + (limb.Parent >= 0 ? $"; grows from b{limb.Parent}{(limbs[limb.Parent].Parent >= 0 ? $", which carries {limbs[limb.Parent].Carries}" : " (a trunk's foot)")}" : "; a trunk's foot")).ToList();

                if (lines.Count > 0)
                {
                    text.AppendLine(title);
                    lines.ForEach(line => text.AppendLine(line));
                }
            }

            List(work == Work.Wiring ? "Tips a little outside the shape, which a bend brings back in:" : "Tips outside the shape, the farthest first:", outside);
            List("Growing tips close to the edge, which will be outside in days (pinch them and they stop for 80 days):", work == Work.Wiring ? [] : shape.Near);
            List("Foliage below the bare-trunk height:", low);
            List("Branches close to snapping (take load off them, or wire them up):", heavy);
            List("Trunks being pulled over by a lopsided crown (cut weight on the side they lean to, far from the foot first; they fall if left):", tipping);

            List(work == Work.Cutting
                ? "Trunks beginning to strain, before any harm (lighten the side their crown hangs to by one small branch, now):"
                : "Branches carrying more than half of what they can, before any harm (wire the worst of them up now, or leave a trunk's foot to the cutter):",
                shape.Watch.Where(id => work == Work.All || limbs[id].Parent < 0 == (work == Work.Cutting)));

            foreach (var foot in tipping.Concat(work == Work.Wiring ? [] : shape.Watch.Where(id => limbs[id].Parent < 0)))
            {
                var heaviest = limbs.Values.Where(limb => limb.Trunk == limbs[foot].Trunk && limb.Parent >= 0 && limb.Carries < MostInOneCut)
                    .OrderByDescending(limb => limb.Load * Math.Sqrt(Math.Pow(limb.Tip.X - limbs[foot].Base.X, 2) + Math.Pow(limb.Tip.Z - limbs[foot].Base.Z, 2))).Take(3);
                text.AppendLine($"  to ease b{foot}'s trunk, cut {(tipping.Contains(foot) ? "all of these now" : "the first of these")}: {string.Join(", ", heaviest.Select(limb => $"b{limb.Id} ({limb.Load:0} g)"))}");
            }

            if (outside.Count + low.Count + heavy.Count + tipping.Count + shape.Watch.Count == 0)
            {
                text.AppendLine(work == Work.All ? "Nothing is outside the shape, nothing is close to snapping and no trunk is tipping." : "Nothing of yours needs doing.");
            }

            return text.ToString();
        }
    }

    /// <summary>The tree seen from the front as a PNG: wood brown, foliage green, foliage outside the
    /// shape red, and the shape as a grey outline.</summary>
    public byte[] Picture()
    {
        var canvas = new Canvas(PictureSize, (238, 238, 238));

        for (var step = 0; step < 180; step++)
        {
            var a = step * Math.PI / 90;
            canvas.Dot(DomeCentre.X + DomeSize.X * Math.Cos(a), DomeCentre.Y + DomeSize.Y * Math.Sin(a), 0.25, (165, 165, 165));
        }

        canvas.Stroke(new Vector3(-13, -2, 0), new Vector3(13, -2, 0), 2.2f, (95, 100, 110));
        Paint(canvas, marked: true);
        return canvas.Png();
    }

    /// <summary>The tree as the gallery shows it to everybody: on paper, in its pot, without the marks that the crew works from.</summary>
    public byte[] Portrait()
    {
        var canvas = new Canvas(PortraitSize, (251, 247, 241), left: -29, bottom: -10, span: 58);
        canvas.Stroke(new Vector3(-22, -6.5f, 0), new Vector3(22, -6.5f, 0), 0.5f, (217, 203, 186));
        canvas.Stroke(new Vector3(-11, -4.2f, 0), new Vector3(11, -4.2f, 0), 2.6f, (79, 89, 99));
        canvas.Stroke(new Vector3(-13, -1.4f, 0), new Vector3(13, -1.4f, 0), 1.1f, (95, 105, 116));
        Paint(canvas, marked: false);
        return canvas.Png();
    }

    private void Paint(Canvas canvas, bool marked)
    {
        IReadOnlyList<Limb> limbs;

        lock (_gate)
        {
            limbs = Posed();
        }

        foreach (var limb in limbs.OrderBy(limb => limb.Base.Z))
        {
            canvas.Stroke(limb.Base, limb.Tip, limb.Radius, marked && limb.Strain >= 0.7f ? (190, 90, 40) : (98, 68, 48));
        }

        foreach (var limb in limbs.Where(limb => limb.Leaves > 0).OrderBy(limb => limb.Tip.Z))
        {
            canvas.Dot(limb.Tip.X, limb.Tip.Y, 1.6 + limb.Leaves * 1.6, marked && (limb.Outside > 0 || limb.Low) ? (214, 70, 55) : marked ? (58, (int)(120 + 40 * limb.Light), 66) : ((int)(70 + 36 * limb.Light), (int)(112 + 34 * limb.Light), (int)(64 + 14 * limb.Light)));
        }
    }

    // A square picture that shows x from left and height from bottom, both for span units: by default the pot, the shape and the room around them
    private sealed class Canvas(int size, (int R, int G, int B) paper, double left = -36, double bottom = -8, double span = 72)
    {
        private readonly byte[] _pixels = Fill(size, paper);

        public byte[] Png() => global::Png.Encode(_pixels, size, size);

        public void Stroke(Vector3 from, Vector3 to, float radius, (int R, int G, int B) colour)
        {
            var steps = Math.Max(1, (int)(Vector3.Distance(from, to) * 4));

            for (var step = 0; step <= steps; step++)
            {
                var at = Vector3.Lerp(from, to, step / (float)steps);
                Dot(at.X, at.Y, Math.Max(0.3, radius), colour);
            }
        }

        public void Dot(double x, double y, double radius, (int R, int G, int B) colour)
        {
            var scale = size / span;
            var (px, py) = ((int)((x - left) * scale), (int)(size - (y - bottom) * scale));
            var reach = (int)Math.Ceiling(radius * scale);

            for (var dy = -reach; dy <= reach; dy++)
            {
                for (var dx = -reach; dx <= reach; dx++)
                {
                    var (ix, iy) = (px + dx, py + dy);

                    if (dx * dx + dy * dy > reach * reach || ix < 0 || iy < 0 || ix >= size || iy >= size)
                    {
                        continue;
                    }

                    var at = (iy * size + ix) * 3;
                    _pixels[at] = (byte)colour.R;
                    _pixels[at + 1] = (byte)colour.G;
                    _pixels[at + 2] = (byte)colour.B;
                }
            }
        }

        private static byte[] Fill(int size, (int R, int G, int B) paper)
        {
            var pixels = new byte[size * size * 3];

            for (var at = 0; at < pixels.Length; at += 3)
            {
                pixels[at] = (byte)paper.R;
                pixels[at + 1] = (byte)paper.G;
                pixels[at + 2] = (byte)paper.B;
            }

            return pixels;
        }
    }

    // The young tree comes from the nursery in shape, and has stood in its pot long enough for its
    // roots to hold it comfortably
    private void Settle()
    {
        for (var round = 0; round < 60; round++)
        {
            var shape = ShapeLocked();
            var stray = shape.Outside.Concat(shape.Low).FirstOrDefault(-1);

            if (stray < 0 || _segments[stray].Parent < 0)
            {
                break;
            }

            Remove(stray);
        }

        foreach (var s in _segments.Values)
        {
            s.Forked = s.Forked && _segments.Values.Any(other => other.Parent == s.Id);
        }

        for (var round = 0; round < 200 && Posed().Any(limb => limb.Parent < 0 && limb.Strain > 0.6f); round++)
        {
            foreach (var limb in Posed().Where(limb => limb.Parent < 0 && limb.Strain > 0.6f).ToList())
            {
                _segments[limb.Id].Support += 0.02f;
            }

            _posed = null;
        }
    }

    private void Plant()
    {
        // A clump: one leading trunk and two lesser ones leaning away from it
        (float Lean, float Around, float Full)[] trunks = [(4, 20, 8.5f), (13, 150, 7), (16, 265, 6.2f)];

        for (var trunk = 0; trunk < trunks.Length; trunk++)
        {
            var (lean, around, full) = trunks[trunk];
            var (l, a) = (lean * MathF.PI / 180, around * MathF.PI / 180);
            var direction = new Vector3(MathF.Sin(l) * MathF.Cos(a), MathF.Cos(l), MathF.Sin(l) * MathF.Sin(a));
            var id = _nextId++;
            _segments[id] = new Segment { Id = id, Parent = -1, Trunk = trunk, Order = 0, Foot = new Vector3(direction.X, 0, direction.Z) * 3.2f, Rest = direction, Length = 2.5f, Full = full };
        }

        _posed = null;
    }

    private List<string> GrowLocked(bool calm)
    {
        var random = new Random(_seed * 7919 + _grown++);
        List<string> events = [];

        if (calm)
        {
            (_rainLeft, _wind, _soil) = (0, 0, 0.6f);
        }
        else
        {
            var rained = _rainLeft > 0;
            _rainLeft = _rainLeft > 0 ? _rainLeft - 1 : random.NextDouble() < 0.07 ? 2 + random.Next(4) : 0;

            // The wind rises and drops over days; a new wind every day threw every branch about
            _wind += (MathF.Pow(random.NextSingle(), 3) - _wind) * 0.3f;

            // Mist rises when the rain stops and on some still days, and the wind clears it
            _fog = rained && _rainLeft == 0 ? 0.9f : random.NextDouble() < 0.05 ? 0.7f : _fog * (_wind > 0.4f ? 0.4f : 0.86f);
        }

        _posed = null;
        var limbs = Posed().ToDictionary(limb => limb.Id);
        var leaves = limbs.Values.Sum(limb => limb.Leaves);

        if (!calm)
        {
            // Rain fills the pot; the tree drinks more the more leaves it has
            _soil = Math.Clamp(_soil + (_rainLeft > 0 ? 0.2f : -0.016f - leaves * 0.0003f), 0, 1);
        }

        var thirst = _soil < 0.12f ? 0.15f : _soil < 0.35f ? 0.5f : 1f;

        // What the tree can spend on growing: its leaves, and the water to use them
        var vigour = Math.Clamp(leaves / 6f, 0.55f, 1f) * thirst;

        var foliage = limbs.Values.GroupBy(limb => limb.Trunk).ToDictionary(group => group.Key, group => group.Sum(limb => limb.Leaves));

        // What the roots can feed is shared out: the more tips, the less each one grows
        var share = Math.Min(1, 1.6f / (1 + limbs.Values.Count(limb => limb.IsTip) / 45f));

        foreach (var s in _segments.Values.ToList())
        {
            s.Age++;
            s.Wired = Math.Max(0, s.Wired - 1);
            s.Pinched = Math.Max(0, s.Pinched - 1);
            var limb = limbs[s.Id];

            if (limb.IsTip && s.Pinched == 0 && s.Length < s.Full)
            {
                // A trunk's own line outgrows its side branches, which is what makes it the trunk
                var rate = (s.Order == 0 ? 0.13f : 0.1f / (1 + 0.18f * s.Order)) * (0.8f + 0.4f * random.NextSingle());
                s.Length = Math.Min(s.Full, s.Length + rate * limb.Light * vigour * share);
            }

            // Wood under strain grows thicker, and a trunk's roots grip harder, as long as that trunk
            // has the leaves to pay for it
            if (limb.Strain >= 0.45f)
            {
                var fed = Math.Clamp(foliage.GetValueOrDefault(s.Trunk) / 9f, 0, 1) * thirst;
                s.Support += (s.Parent < 0 ? 0.002f : 0.0015f) * fed;
            }

            s.Shaded = limb.IsTip && limb.Light <= 0.3f && s.Parent >= 0 ? s.Shaded + 1 : 0;
            s.Dry = limb.IsTip && _soil < 0.12f && s.Parent >= 0 ? s.Dry + 1 : 0;

            if (s.Length >= s.Full && !s.Forked && s.Pinched == 0 && _segments.Count < MaxSegments)
            {
                s.Forked = true;

                // The line carries on, bending a little towards the light above
                // and a trunk winds as it goes, which is the movement a bonsai is grown for
                Shoot(s, Vector3.Normalize(s.Rest + Vector3.UnitY * (s.Order == 0 ? 0.3f : 0.1f) + Jitter(random, s.Order == 0 ? 0.55f : 0.2f)), s.Order, random);
                // Nothing branches off low on a trunk: the trunks stay bare
                var sides = limb.Tip.Y < BareBelow + 2 ? 0 : s.Order == 0 ? 1 + (random.NextDouble() < 0.5 ? 1 : 0) : random.NextDouble() < 0.55 ? 1 : 0;

                for (var side = 0; side < sides; side++)
                {
                    Shoot(s, Side(s, random), s.Order + 1, random);
                }
            }
            else if (s.Budding > 0 && _segments.Count < MaxSegments)
            {
                s.Budding--;

                if (random.NextDouble() < 0.45 && _segments.Values.Count(other => other.Parent == s.Id) < 3)
                {
                    Shoot(s, Side(s, random), s.Order + 1, random);
                }
            }
        }

        _posed = null;

        foreach (var limb in Posed())
        {
            if (!_segments.TryGetValue(limb.Id, out var s))
            {
                continue;
            }

            if (s.Parent < 0)
            {
                if (!calm)
                {
                    Lean(s, limb, events);
                }
            }
            else if (limb.IsTip && (s.Shaded >= ShadeDays || s.Dry >= DroughtDays))
            {
                Note(Time, s.Dry >= DroughtDays ? "drought" : "shade", s.Id, limb.Base, Remove(s.Id));
            }
            else if (limb.Strain >= 1 && s.Wired == 0 && s.Age > 6)
            {
                events.Add($"b{s.Id} snapped under {limb.Load:0} g");
                Note(Time, "snap", s.Id, limb.Base, Remove(s.Id));
            }
        }

        _posed = null;
        return events;
    }

    // A trunk whose crown pulls harder than its roots hold goes over a little more each day, which
    // moves the crown further out and makes it pull harder still
    private void Lean(Segment foot, Limb limb, List<string> events)
    {
        if (limb.Strain < 1)
        {
            return;
        }

        var crown = Posed().Where(other => other.Trunk == foot.Trunk).Aggregate(Vector3.Zero, (sum, other) => sum + (other.Tip - limb.Base) * other.Load) with { Y = 0 };

        if (crown.LengthSquared() < 1e-6f)
        {
            return;
        }

        var over = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, Vector3.Normalize(crown)));
        Turn(foot.Id, Quaternion.CreateFromAxisAngle(over, Math.Min(1.2f, 0.25f + 0.6f * (limb.Strain - 1)) * MathF.PI / 180));
        var tilt = MathF.Acos(Math.Clamp(Vector3.Dot(foot.Rest, Vector3.UnitY), -1, 1)) * 180 / MathF.PI;

        if (tilt < FallDegrees)
        {
            return;
        }

        var fallen = _segments.Values.Where(other => other.Parent == foot.Id).Select(other => other.Id).ToList().SelectMany(Remove).ToList();
        foot.Rest = Vector3.Normalize(foot.Rest + Vector3.UnitY);
        foot.Length = Math.Min(foot.Length, 2.5f);
        events.Add($"the trunk on b{foot.Id} fell over");
        Fallen.Value++;
        Note(Time, "fell", foot.Id, limb.Base, fallen);
    }

    private void Turn(int segment, Quaternion by)
    {
        foreach (var id in Subtree(segment))
        {
            _segments[id].Rest = Vector3.Normalize(Vector3.Transform(_segments[id].Rest, by));
        }

        _posed = null;
    }

    private void Shoot(Segment from, Vector3 direction, int order, Random random)
    {
        var id = _nextId++;
        var full = Math.Max(2.4f, (from.Trunk == 0 ? 7.2f : 6f) - (order == 0 ? 0 : 1.6f) - 0.7f * order - 0.25f * Depth(from)) * (0.85f + 0.3f * random.NextSingle());
        _segments[id] = new Segment { Id = id, Parent = from.Id, Trunk = from.Trunk, Order = order, Rest = direction, Length = 0.4f, Full = full };
        _posed = null;
    }

    private int Depth(Segment s)
    {
        var depth = 0;

        while (s.Parent >= 0)
        {
            s = _segments[s.Parent];
            depth++;
        }

        return depth;
    }

    private static Vector3 Jitter(Random random, float size) => new((random.NextSingle() - 0.5f) * size, (random.NextSingle() - 0.5f) * size, (random.NextSingle() - 0.5f) * size);

    // A side shoot leaves the wood at a wide angle, somewhere around it, and reaches out more than up,
    // which is what gives a bonsai its layers
    private static Vector3 Side(Segment from, Random random)
    {
        var axis = from.Rest;
        var across = Vector3.Cross(axis, MathF.Abs(axis.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY);
        across = Vector3.Transform(Vector3.Normalize(across), Quaternion.CreateFromAxisAngle(axis, (float)(random.NextDouble() * Math.PI * 2)));
        var angle = (50 + 25 * random.NextSingle()) * MathF.PI / 180;
        var direction = axis * MathF.Cos(angle) + across * MathF.Sin(angle);
        return Vector3.Normalize(new Vector3(direction.X, direction.Y * 0.55f + 0.12f, direction.Z));
    }

    private Segment Find(int segment) => _segments.TryGetValue(segment, out var found)
        ? found
        : throw new InvalidOperationException($"The tree has no b{segment} any more; call survey for what it has now");

    private List<int> Subtree(int segment)
    {
        var inside = new HashSet<int> { segment };

        foreach (var s in _segments.Values)
        {
            if (inside.Contains(s.Parent))
            {
                inside.Add(s.Id);
            }
        }

        return [.. inside];
    }

    private List<Limb> Remove(int segment)
    {
        var gone = Subtree(segment).ToHashSet();
        List<Limb> fallen = [.. Posed().Where(limb => gone.Contains(limb.Id))];

        foreach (var id in gone)
        {
            _segments.Remove(id);
        }

        if (fallen.Count > 0 && _segments.TryGetValue(fallen[0].Parent, out var parent) && !_segments.Values.Any(other => other.Parent == parent.Id))
        {
            // A stub left without a tip grows on from where it was cut
            parent.Forked = false;
        }

        _posed = null;
        return fallen;
    }

    private void Done(string who, string what, int segment, Vector3 at, string done, IReadOnlyList<Limb> fallen)
    {
        Last.Value = $"{who}: {done}";
        Note(who, what, segment, at, fallen);
        Revision.Value++;
    }

    private void Note(string who, string what, int segment, Vector3 at, IReadOnlyList<Limb> fallen)
    {
        Marks.Add(new Mark(++_nextStamp, who, what, segment, at, fallen));

        while (Marks.Count > MarksKept)
        {
            Marks.RemoveAt(0);
        }
    }

    // The tree as physics leaves it: thickness from what each segment carries, light from what stands
    // above each tip, a sag for every branch from the weight on it, and for every trunk how hard its
    // crown pulls it over
    private List<Limb> Posed()
    {
        if (_posed is not null)
        {
            return _posed;
        }

        var ids = _segments.Keys.ToList();
        var children = ids.ToDictionary(id => id, _ => new List<int>());

        foreach (var s in _segments.Values.Where(s => s.Parent >= 0))
        {
            children[s.Parent].Add(s.Id);
        }

        var radius = new Dictionary<int, float>();
        var carries = new Dictionary<int, int>();
        var pad = new Dictionary<int, float>();

        // Tips first: a segment is as thick as what it feeds (the pipe model), never thinner than its
        // age makes it, and thicker where it grew support
        foreach (var id in Enumerable.Reverse(ids))
        {
            var s = _segments[id];
            var kids = children[id];
            var fed = MathF.Pow(kids.Sum(kid => MathF.Pow(radius[kid], 2.6f)), 1 / 2.6f);
            radius[id] = Math.Max(fed * 1.05f, TipRadius + Math.Min(s.Age, 60) * 0.0015f) + s.Support;
            carries[id] = kids.Sum(kid => carries[kid] + 1);
            // A tip carries a full pad, and the thin wood behind it a smaller one, so a branch is green along its length
            pad[id] = kids.Count == 0 ? 0.5f + 0.5f * Math.Min(1, s.Length / Math.Max(1, s.Full)) : s.Order > 0 && fed < 0.42f ? 0.5f : 0;
        }

        // A first pass with nothing sagging gives every segment a place, which the loads are measured from
        var basis = new Dictionary<int, Vector3>();
        var tip = new Dictionary<int, Vector3>();

        foreach (var id in ids)
        {
            var s = _segments[id];
            basis[id] = s.Parent < 0 ? s.Foot : tip[s.Parent];
            tip[id] = basis[id] + s.Rest * s.Length;
        }

        var mass = new Dictionary<int, float>();
        var centre = new Dictionary<int, Vector3>();
        var wet = _rainLeft > 0 ? WetPad : 1;

        foreach (var id in Enumerable.Reverse(ids))
        {
            var s = _segments[id];
            var own = WoodDensity * MathF.PI * radius[id] * radius[id] * s.Length + PadGrams * pad[id] * wet;
            var total = own;
            var weighted = (basis[id] + tip[id]) / 2 * own;

            foreach (var kid in children[id])
            {
                total += mass[kid];
                weighted += centre[kid] * mass[kid];
            }

            mass[id] = total;
            centre[id] = weighted / total;
        }

        var turned = new Dictionary<int, Quaternion>();
        var sag = new Dictionary<int, float>();
        var strain = new Dictionary<int, float>();
        var gust = 1 + 0.7f * _wind;

        foreach (var id in ids)
        {
            var s = _segments[id];
            var carried = s.Parent < 0 ? Quaternion.Identity : turned[s.Parent];
            var pointing = Vector3.Normalize(Vector3.Transform(s.Rest, carried));
            var arm = centre[id] - basis[id];
            var lever = MathF.Sqrt(arm.X * arm.X + arm.Z * arm.Z);
            var moment = mass[id] * lever * gust;
            var down = Vector3.Cross(pointing, -Vector3.UnitY);

            if (s.Parent < 0)
            {
                sag[id] = 0;
                strain[id] = moment / (YoungRootHold + RootHold * MathF.Pow(radius[id], 3));
            }
            else
            {
                // A gust strains the wood in full, but it only hangs lower by a little: wind shakes a
                // branch, it does not hold it down
                var held = s.Wired > 0 || down.LengthSquared() < 1e-6f;
                var pull = SagPerLoad * moment / MathF.Pow(radius[id], 3);
                sag[id] = held ? 0 : pull / gust * (1 + 0.12f * _wind);
                strain[id] = held ? 0 : pull / SnapDegrees;
            }

            var own = sag[id] > 0 ? Quaternion.CreateFromAxisAngle(Vector3.Normalize(down), Math.Min(MaxSag, sag[id]) * MathF.PI / 180) : Quaternion.Identity;
            turned[id] = own * carried;
            basis[id] = s.Parent < 0 ? s.Foot : tip[s.Parent];
            tip[id] = basis[id] + Vector3.Normalize(Vector3.Transform(s.Rest, turned[id])) * s.Length;
        }

        var pads = ids.Where(id => pad[id] > 0).Select(id => tip[id]).ToList();
        _posed = [];

        foreach (var id in ids)
        {
            var s = _segments[id];
            var at = tip[id];

            // Every pad standing above a tip, close by, takes some of its light
            var above = pads.Count(other => other.Y > at.Y + 1.5f && (other.X - at.X) * (other.X - at.X) + (other.Z - at.Z) * (other.Z - at.Z) < 36);
            var light = Math.Clamp(1 - 0.2f * above, 0.2f, 1);
            var scaled = (at - DomeCentre) / DomeSize;

            // Under the dome's middle the shape goes straight down to the bare trunks
            scaled.Y = at.Y < DomeCentre.Y ? scaled.Y * 0.5f : scaled.Y;
            var outside = pad[id] > 0 && at.Y >= BareBelow ? Math.Max(0, (scaled.Length() - 1) * (DomeSize.X + DomeSize.Y) / 2) : 0;
            var near = outside == 0 && children[id].Count == 0 && s.Pinched == 0 && at.Y >= BareBelow && scaled.Length() > 0.86f;
            _posed.Add(new Limb(id, s.Parent, s.Trunk, basis[id], at, radius[id], pad[id], sag[id], mass[id], strain[id], light, outside, near, pad[id] > 0 && at.Y < BareBelow, children[id].Count == 0, s.Wired > 0, s.Pinched > 0, carries[id], s.Age));
        }

        return _posed;
    }

    private Shape ShapeLocked()
    {
        var limbs = Posed();
        var pads = limbs.Where(limb => limb.Leaves > 0).ToList();
        List<int> outside = [.. pads.Where(limb => limb.Outside > 0).OrderByDescending(limb => limb.Outside).Select(limb => limb.Id)];
        List<int> low = [.. pads.Where(limb => limb.Low).Select(limb => limb.Id)];
        List<int> heavy = [.. limbs.Where(limb => limb.Parent >= 0 && limb.Strain >= 0.7f && !limb.Wired).OrderByDescending(limb => limb.Strain).Select(limb => limb.Id)];
        List<int> tipping = [.. limbs.Where(limb => limb.Parent < 0 && limb.Strain >= 0.8f).OrderByDescending(limb => limb.Strain).Select(limb => limb.Id)];

        // The dome in twelve parts, six around and two high: a full tree has foliage in every one
        var filled = pads.Where(limb => limb.Outside == 0 && !limb.Low)
            .Select(limb => ((int)((Math.Atan2(limb.Tip.Z, limb.Tip.X) + Math.PI) / (Math.PI / 3)) % 6, limb.Tip.Y > DomeCentre.Y ? 1 : 0))
            .Distinct().Count();
        var fill = filled / (double)Cells;
        var weight = pads.Sum(limb => limb.Leaves);
        var lean = weight > 0 ? Math.Sqrt(Math.Pow(pads.Sum(limb => limb.Tip.X * limb.Leaves) / weight, 2) + Math.Pow(pads.Sum(limb => limb.Tip.Z * limb.Leaves) / weight, 2)) : 0;
        var trunks = limbs.Count(limb => limb.Parent < 0 && limb.Carries > 0);

        var lost = Math.Min(36, outside.Count * 3.5)
            + Math.Min(12, low.Count * 4)
            + Math.Min(10, lean * 1.5)
            + Math.Min(26, Math.Max(0, EnoughLeaves - pads.Count) * 2.5)
            + (1 - fill) * 26
            + Math.Min(12, heavy.Count * 4)
            + Math.Min(18, tipping.Count * 9)
            + (limbs.Count(limb => limb.Parent < 0) - trunks) * 15
            + (_soil < 0.2f ? 8 : 0);
        return new Shape((int)Math.Round(Math.Clamp(100 - lost, 0, 100)), pads.Count, limbs.Count, trunks, fill, lean, limbs.Max(limb => limb.Tip.Y), outside, [.. limbs.Where(limb => limb.Near).Select(limb => limb.Id)], low, heavy, tipping,
            [.. limbs.Where(limb => !limb.Wired && (limb.Parent < 0 ? limb.Strain is >= 0.55f and < 0.8f : limb.Strain is >= 0.45f and < 0.7f)).OrderByDescending(limb => limb.Strain).Select(limb => limb.Id)]);
    }
}

/// <summary>Writes 8-bit RGB pixels as a PNG, so the tree needs no image library.</summary>
public static class Png
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static byte[] Encode(byte[] rgb, int width, int height)
    {
        using var raw = new MemoryStream();

        using (var zlib = new System.IO.Compression.ZLibStream(raw, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
        {
            for (var y = 0; y < height; y++)
            {
                zlib.WriteByte(0);
                zlib.Write(rgb, y * width * 3, width * 3);
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = 2;

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", raw.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void WriteChunk(Stream png, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        var typed = Encoding.ASCII.GetBytes(type);
        png.Write(typed);
        png.Write(data);
        var crc = 0xFFFFFFFFu;

        foreach (var value in typed.Concat(data))
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        BinaryPrimitives.WriteUInt32BigEndian(number, crc ^ 0xFFFFFFFFu);
        png.Write(number);
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];

        for (uint n = 0; n < 256; n++)
        {
            var c = n;

            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
