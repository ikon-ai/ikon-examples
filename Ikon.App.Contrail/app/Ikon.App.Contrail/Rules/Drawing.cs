using System.Numerics;

/// <summary>Where to look at a drawing from.</summary>
/// <param name="Toward">The direction from the drawing to the eye, with a length of 1.</param>
public sealed record Viewpoint(Vector3 Toward, Vector3 Middle, Vector3 Up);

/// <param name="By">The user id of the one who drew it.</param>
public sealed record Stroke(string By, IReadOnlyList<Dot> Dots);

/// <summary>A drawing made of trails: the strokes of one pilot, with those that others drew beside them.</summary>
public static class Drawing
{
    public const int FewestDots = 12;
    private const int LongestTitle = 40;

    // Strokes of others that come this near belong to the drawing
    private const float Beside = 120;

    // Own strokes that are nearer to each other than this are one drawing
    private const float Together = 280;
    private const int MostDots = 1500;

    /// <summary>One short line of letters and digits, or "" when nothing is left.</summary>
    public static string CleanTitle(string? title)
    {
        var kept = Regex.Replace(new string([.. (title ?? "").Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '\'')]), @"\s+", " ").Trim();
        return kept.Length <= LongestTitle ? kept : "";
    }

    public static string? WhyNotKeep(IReadOnlyList<IReadOnlyList<Dot>> own) =>
        own.Sum(s => s.Count) < FewestDots ? "Draw something first. Your trail is the pen." : null;

    /// <summary>The strokes to keep: the pilot's newest drawing, and what others drew in the same piece of the sky.</summary>
    public static IReadOnlyList<Stroke> Gather(string by, IReadOnlyList<IReadOnlyList<Dot>> own, IEnumerable<(string By, IReadOnlyList<IReadOnlyList<Dot>> Strokes)> others)
    {
        own = Newest(own);
        var mine = own.SelectMany(s => s).Select(At).ToList();
        var (low, high) = (mine.Aggregate(Vector3.Min) - new Vector3(Beside), mine.Aggregate(Vector3.Max) + new Vector3(Beside));

        bool IsNear(Dot dot) => Vector3.Clamp(At(dot), low, high) == At(dot) && mine.Any(m => Vector3.Distance(m, At(dot)) < Beside);

        // Of somebody who only flew past, the rest of the way is left out
        var near = others.SelectMany(o => o.Strokes.Select(s => new Stroke(o.By, [.. s.SkipWhile(d => !IsNear(d)).TakeWhile(IsNear)]))).Where(s => s.Dots.Count > 1);
        List<Stroke> all = [.. own.Select(s => new Stroke(by, s)), .. near];
        var every = all.Sum(s => s.Dots.Count) / MostDots + 1;
        return [.. all.Select(s => s with { Dots = [.. s.Dots.Where((_, i) => i % every == 0 || i == s.Dots.Count - 1)] })];
    }

    /// <summary>The last stroke that is long enough, with the strokes near it. What was drawn elsewhere on the way there is another drawing.</summary>
    private static List<IReadOnlyList<Dot>> Newest(IReadOnlyList<IReadOnlyList<Dot>> own)
    {
        var rest = own.ToList();
        List<IReadOnlyList<Dot>> drawing = [rest.LastOrDefault(s => s.Count >= FewestDots) ?? rest[^1]];
        rest.Remove(drawing[0]);

        for (var i = 0; i < drawing.Count; i++)
        {
            var near = rest.Where(s => s.Any(a => drawing[i].Any(b => Vector3.Distance(At(a), At(b)) < Together))).ToList();
            drawing.AddRange(near);
            rest.RemoveAll(near.Contains);
        }

        return drawing;
    }

    private static Vector3 At(Dot dot) => new(dot.X, dot.Y, dot.Z);

    /// <summary>Looks straight at the plane that the drawing lies in: from above for a drawing on the flat, and from the side for one that stands.</summary>
    public static Viewpoint Best(IReadOnlyList<IReadOnlyList<Dot>> strokes)
    {
        var dots = strokes.SelectMany(s => s).Select(At).ToList();
        var middle = (dots.Aggregate(Vector3.Min) + dots.Aggregate(Vector3.Max)) / 2;
        var normal = Normal(dots);
        Vector3 up;

        if (MathF.Abs(normal.Y) > 0.6f)
        {
            normal = Vector3.UnitY;
            up = -Vector3.UnitZ;
        }
        else
        {
            normal = Vector3.Normalize(normal with { Y = 0 });
            up = Vector3.UnitY;
            var right = Vector3.Cross(up, normal);

            // Drawn from left to right, as one writes
            if (Vector3.Dot(dots[^1] - dots[0], right) < 0)
            {
                normal = -normal;
            }
        }

        return new Viewpoint(normal, middle, up);
    }

    /// <summary>The direction in which the dots spread the least.</summary>
    private static Vector3 Normal(IReadOnlyList<Vector3> dots)
    {
        var middle = dots.Aggregate(Vector3.Zero, (a, b) => a + b) / dots.Count;
        float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;

        foreach (var d in dots.Select(d => d - middle))
        {
            (xx, xy, xz, yy, yz, zz) = (xx + d.X * d.X, xy + d.X * d.Y, xz + d.X * d.Z, yy + d.Y * d.Y, yz + d.Y * d.Z, zz + d.Z * d.Z);
        }

        // The largest direction of (spread - covariance) is the smallest of the covariance
        var spread = xx + yy + zz;
        var normal = Vector3.Normalize(new Vector3(0.31f, 0.9f, 0.27f));

        for (var i = 0; i < 60 && spread > 0; i++)
        {
            normal = Vector3.Normalize(new Vector3(
                (spread - xx) * normal.X - xy * normal.Y - xz * normal.Z,
                -xy * normal.X + (spread - yy) * normal.Y - yz * normal.Z,
                -xz * normal.X - yz * normal.Y + (spread - zz) * normal.Z));
        }

        return normal;
    }

    /// <summary>Hangs a kept drawing upright in the sky.</summary>
    /// <param name="heading">The way somebody looks who sees it from the front.</param>
    /// <param name="size">Its larger side, in metres.</param>
    public static IReadOnlyList<IReadOnlyList<Dot>> Hang(IReadOnlyList<IReadOnlyList<Dot>> strokes, Vector3 middle, float heading, float size)
    {
        var flat = Flatten(strokes, Best(strokes));
        var largest = MathF.Max(1, flat.SelectMany(s => s).Max(p => MathF.Max(MathF.Abs(p.X), MathF.Abs(p.Y))) * 2);
        var (sin, cos) = MathF.SinCos(heading * MathF.PI / 180);
        var right = new Vector3(cos, 0, sin);
        return [.. flat.Select(s => (IReadOnlyList<Dot>)[.. s.Select(p =>
        {
            var place = middle + right * (p.X / largest * size) + Vector3.UnitY * (p.Y / largest * size);
            return new Dot(place.X, place.Y, place.Z, 0);
        })])];
    }

    /// <summary>The strokes as somebody sees them from a point, in metres to the right of the middle and above it.</summary>
    public static IReadOnlyList<IReadOnlyList<Vector2>> Flatten(IReadOnlyList<IReadOnlyList<Dot>> strokes, Viewpoint view)
    {
        var side = Vector3.Normalize(Vector3.Cross(view.Up, view.Toward));
        var top = Vector3.Cross(view.Toward, side);
        return [.. strokes.Select(s => (IReadOnlyList<Vector2>)[.. s.Select(d => new Vector2(Vector3.Dot(At(d) - view.Middle, side), Vector3.Dot(At(d) - view.Middle, top)))])];
    }

    /// <summary>The bytes of a drawing in the database: for each stroke how many dots it has, then the dots in quarters of a metre.</summary>
    public static byte[] ToBytes(IReadOnlyList<IReadOnlyList<Dot>> strokes)
    {
        var bytes = new byte[strokes.Sum(s => 2 + s.Count * 6)];
        var at = bytes.AsSpan();

        foreach (var stroke in strokes)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(at, (ushort)stroke.Count);
            at = at[2..];

            foreach (var dot in stroke)
            {
                FlightRules.PackPlace(at, dot.X, dot.Y, dot.Z);
                at = at[6..];
            }
        }

        return bytes;
    }

    public static IReadOnlyList<IReadOnlyList<Dot>> FromBytes(ReadOnlySpan<byte> bytes)
    {
        List<IReadOnlyList<Dot>> strokes = [];

        while (bytes.Length >= 2)
        {
            var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
            bytes = bytes[2..];
            var stroke = new Dot[count];

            for (var i = 0; i < count; i++)
            {
                stroke[i] = new Dot(BinaryPrimitives.ReadInt16LittleEndian(bytes) / 4f, BinaryPrimitives.ReadInt16LittleEndian(bytes[2..]) / 4f, BinaryPrimitives.ReadInt16LittleEndian(bytes[4..]) / 4f, 0);
                bytes = bytes[6..];
            }

            strokes.Add(stroke);
        }

        return strokes;
    }
}
