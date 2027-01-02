using System.Numerics;

public class DrawingTests
{
    private static IReadOnlyList<Dot> Circle(Func<float, float, Vector3> at) => [.. Enumerable.Range(0, 37).Select(i =>
    {
        var (sin, cos) = MathF.SinCos(i * MathF.PI / 18);
        var p = at(sin * 300, cos * 300);
        return new Dot(p.X, p.Y, p.Z, i);
    })];

    [Fact]
    public void A_flat_ring_is_seen_from_above_and_a_standing_one_from_the_side()
    {
        var above = Drawing.Best([Circle((a, b) => new Vector3(a, 700, b))]);
        Assert.Equal(Vector3.UnitY, above.Toward);
        var beside = Drawing.Best([Circle((a, b) => new Vector3(a, 700 + b, 0))]);
        Assert.Equal(1, MathF.Abs(beside.Toward.Z), 0.01f);
    }

    [Fact]
    public void A_kept_drawing_comes_back_as_it_was()
    {
        IReadOnlyList<IReadOnlyList<Dot>> strokes = [[new(1, 2, 3, 0), new(-800.25f, 900, 7000.5f, 0)], [new(5, 5, 5, 0)]];
        Assert.Equal(strokes.SelectMany(s => s), Drawing.FromBytes(Drawing.ToBytes(strokes)).SelectMany(s => s));
    }

    [Fact]
    public void A_drawing_hangs_upright_at_its_size()
    {
        var hung = Drawing.Hang([Circle((a, b) => new Vector3(a, 700, b))], new Vector3(1000, 800, 1000), 90, 600).SelectMany(s => s).ToList();
        Assert.Equal(600, hung.Max(d => d.Y) - hung.Min(d => d.Y), 25f);

        // Seen by somebody who looks east, so it has no depth in that direction
        Assert.All(hung, d => Assert.Equal(1000, d.X, 1f));
    }

    [Fact]
    public void Eyes_and_a_mouth_belong_to_the_face_and_a_trail_from_the_way_there_does_not()
    {
        IReadOnlyList<Dot> Line(float x, float z, int dots) => [.. Enumerable.Range(0, dots).Select(i => new Dot(x + i * 25, 700, z, i))];
        var way = Line(-3000, 900, 30);
        var face = Circle((a, b) => new Vector3(a, 700, b));
        var eye = Line(-60, -80, 3);
        Assert.Equal([face, eye], Drawing.Gather("me", [way, face, eye], []).Select(s => s.Dots));
    }

    [Fact]
    public void Of_somebody_who_flew_past_only_the_part_beside_the_drawing_is_kept()
    {
        var own = Circle((a, b) => new Vector3(a, 700, b));
        IReadOnlyList<Dot> past = [.. Enumerable.Range(0, 60).Select(i => new Dot(-3000 + i * 100, 700, 300, i))];
        IReadOnlyList<Dot> far = [new(3000, 700, 0, 0), new(3100, 700, 0, 0)];
        var kept = Drawing.Gather("me", [own], [("them", [past, far])]);
        Assert.Equal(["me", "them"], kept.Select(s => s.By));
        Assert.InRange(kept[1].Dots.Count, 2, 8);
        Assert.All(kept[1].Dots, d => Assert.InRange(d.X, -420, 420));
    }
}
