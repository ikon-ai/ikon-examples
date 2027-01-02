/// <summary>A place on a picture, as shares of its width and height from the top-left corner.</summary>
public readonly record struct Box(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;
    public double Height => Bottom - Top;
    public (double X, double Y) Middle => ((Left + Right) / 2, (Top + Bottom) / 2);

    /// <summary>False for a place that a model has made up: outside the picture, or without a size.</summary>
    public bool IsReal => double.IsFinite(Left + Top + Right + Bottom) && Left >= 0 && Top >= 0 && Right <= 1 && Bottom <= 1 && Width > 0.0005 && Height > 0.0005;

    public bool Has((double X, double Y) point) => point.X >= Left && point.X <= Right && point.Y >= Top && point.Y <= Bottom;

    public Box Grow(double x, double y) => new(Math.Max(0, Left - x), Math.Max(0, Top - y), Math.Min(1, Right + x), Math.Min(1, Bottom + y));

    /// <summary>The same place on the whole picture, for a place that was found on a piece cut out of it.</summary>
    public Box Outside(Box piece) => new(piece.Left + (Left * piece.Width), piece.Top + (Top * piece.Height), piece.Left + (Right * piece.Width), piece.Top + (Bottom * piece.Height));
}
