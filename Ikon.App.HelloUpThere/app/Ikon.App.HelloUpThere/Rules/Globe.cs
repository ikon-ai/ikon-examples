/// <summary>The round world as 642 places to stand on, each with its neighbours. People walk from place to place, and everything that stands on the ground has a place of its own.</summary>
public static class Globe
{
    /// <summary>From the middle of the world to the sea. The same as RADIUS in ground.ts.</summary>
    public const float Radius = 8;

    public static IReadOnlyList<Vector3> Places { get; }

    public static IReadOnlyList<int[]> Beside { get; }

    static Globe()
    {
        var t = (1 + MathF.Sqrt(5)) / 2;
        List<Vector3> places = [new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1)];
        List<(int A, int B, int C)> faces = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)];

        for (var i = 0; i < places.Count; i++)
        {
            places[i] = Vector3.Normalize(places[i]);
        }

        for (var round = 0; round < 3; round++)
        {
            var middles = new Dictionary<(int, int), int>();
            var finer = new List<(int, int, int)>();

            int Middle(int a, int b)
            {
                var key = (Math.Min(a, b), Math.Max(a, b));

                if (!middles.TryGetValue(key, out var at))
                {
                    at = places.Count;
                    places.Add(Vector3.Normalize(places[a] + places[b]));
                    middles[key] = at;
                }

                return at;
            }

            foreach (var (a, b, c) in faces)
            {
                var (ab, bc, ca) = (Middle(a, b), Middle(b, c), Middle(c, a));
                finer.AddRange([(a, ab, ca), (b, bc, ab), (c, ca, bc), (ab, bc, ca)]);
            }

            faces = finer;
        }

        var beside = places.Select(_ => new SortedSet<int>()).ToArray();

        foreach (var (a, b, c) in faces)
        {
            beside[a].UnionWith([b, c]);
            beside[b].UnionWith([a, c]);
            beside[c].UnionWith([a, b]);
        }

        Places = places;
        Beside = [.. beside.Select(b => b.ToArray())];
    }

    public static int Nearest(Vector3 at, Func<int, bool>? where = null)
    {
        var (best, closest) = (-1, -2f);

        for (var i = 0; i < Places.Count; i++)
        {
            var close = Vector3.Dot(Places[i], at);

            if (close > closest && (where == null || where(i)))
            {
                (best, closest) = (i, close);
            }
        }

        return best;
    }

    /// <summary>The angle between two directions, in radians.</summary>
    public static float Apart(Vector3 a, Vector3 b) => MathF.Acos(Math.Clamp(Vector3.Dot(a, b), -1, 1));

    /// <summary>Whether three numbers from a browser point somewhere.</summary>
    public static bool IsDirection(Vector3 v) => float.IsFinite(v.X + v.Y + v.Z) && v.Length() is > 0.5f and < 2f;
}
