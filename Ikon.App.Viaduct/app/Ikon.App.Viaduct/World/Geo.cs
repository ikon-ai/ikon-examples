/// <summary>Plane geometry in site metres. Points are [x, y] arrays, as they arrive from site.json.</summary>
public static class Geo
{

    public static double Dist(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

    public static (double X0, double Y0, double X1, double Y1) Bounds(List<List<double[]>> rings)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (var ring in rings)
        {
            foreach (var p in ring)
            {
                x0 = Math.Min(x0, p[0]);
                y0 = Math.Min(y0, p[1]);
                x1 = Math.Max(x1, p[0]);
                y1 = Math.Max(y1, p[1]);
            }
        }

        return (x0, y0, x1, y1);
    }

    public static bool InRing(List<double[]> ring, double x, double y)
    {
        var inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            double xi = ring[i][0], yi = ring[i][1], xj = ring[j][0], yj = ring[j][1];
            if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    public static bool InRings(List<List<double[]>> rings, double x, double y)
    {
        foreach (var ring in rings)
        {
            if (InRing(ring, x, y))
            {
                return true;
            }
        }

        return false;
    }

    public static double DistanceToSegment(double x, double y, double[] a, double[] b)
    {
        double dx = b[0] - a[0], dy = b[1] - a[1];
        var len2 = dx * dx + dy * dy;
        var t = len2 > 0 ? Math.Clamp(((x - a[0]) * dx + (y - a[1]) * dy) / len2, 0, 1) : 0;
        return Dist(x, y, a[0] + t * dx, a[1] + t * dy);
    }

    public static double DistanceToPolyline(List<double[]> pts, double x, double y)
    {
        var best = double.MaxValue;
        for (var i = 0; i + 1 < pts.Count; i++)
        {
            best = Math.Min(best, DistanceToSegment(x, y, pts[i], pts[i + 1]));
        }

        return best;
    }

    public static double DistanceToRing(List<double[]> ring, double x, double y)
    {
        var best = double.MaxValue;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            best = Math.Min(best, DistanceToSegment(x, y, ring[j], ring[i]));
        }

        return best;
    }

    /// <summary>0 inside, else the distance to the nearest edge.</summary>
    public static double DistanceToRings(List<List<double[]>> rings, double x, double y)
    {
        if (InRings(rings, x, y))
        {
            return 0;
        }

        var best = double.MaxValue;
        foreach (var ring in rings)
        {
            best = Math.Min(best, DistanceToRing(ring, x, y));
        }

        return best;
    }
}
