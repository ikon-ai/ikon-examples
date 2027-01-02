/// <summary>A turned rectangle on the floor.</summary>
public readonly record struct Box(double X, double Y, double HalfWidth, double HalfDepth, double Turn)
{
    private double Cos => Math.Cos(Turn * Math.PI / 180);
    private double Sin => Math.Sin(Turn * Math.PI / 180);

    /// <summary>How far it reaches from its centre along x and y.</summary>
    public (double X, double Y) Reach => (HalfWidth * Math.Abs(Cos) + HalfDepth * Math.Abs(Sin), HalfWidth * Math.Abs(Sin) + HalfDepth * Math.Abs(Cos));

    /// <summary>A point in the box's own directions: across, and towards its front.</summary>
    public (double Across, double Front) Inside(double x, double y) => ((x - X) * Cos + (y - Y) * Sin, -(x - X) * Sin + (y - Y) * Cos);

    public (double X, double Y) Outside(double across, double front) => (X + across * Cos - front * Sin, Y + across * Sin + front * Cos);

    public bool Holds(double x, double y) => Inside(x, y) is var p && Math.Abs(p.Across) <= HalfWidth && Math.Abs(p.Front) <= HalfDepth;

    public double DistanceTo(double x, double y)
    {
        var p = Inside(x, y);
        return Math.Sqrt(Math.Pow(Math.Max(0, Math.Abs(p.Across) - HalfWidth), 2) + Math.Pow(Math.Max(0, Math.Abs(p.Front) - HalfDepth), 2));
    }

    /// <summary>The shortest move that takes this box off the other, or null when they don't overlap.</summary>
    public (double X, double Y)? WayOff(Box other)
    {
        var least = double.MaxValue;
        (double X, double Y) way = default;

        foreach (var (x, y) in new[] { (Cos, Sin), (-Sin, Cos), (other.Cos, other.Sin), (-other.Sin, other.Cos) })
        {
            var apart = (X - other.X) * x + (Y - other.Y) * y;
            var overlap = Along(x, y) + other.Along(x, y) - Math.Abs(apart);

            if (overlap <= 0)
            {
                return null;
            }

            if (overlap < least)
            {
                least = overlap;
                way = apart < 0 ? (-x * overlap, -y * overlap) : (x * overlap, y * overlap);
            }
        }

        return way;
    }

    private double Along(double x, double y) => HalfWidth * Math.Abs(Cos * x + Sin * y) + HalfDepth * Math.Abs(-Sin * x + Cos * y);
}
