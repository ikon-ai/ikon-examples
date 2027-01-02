/// <summary>Decides whether two looks at a screen agree well enough to point there.</summary>
public static class Aim
{
    // The second look sees this much of the screen around the place, so that it can also find a neighbour that fits better
    private const double PieceWidth = 0.30;
    private const double PieceHeight = 0.34;

    /// <summary>Below this the first look only guesses, in percent.</summary>
    public const int LeastSure = 40;

    /// <summary>The piece of the picture to enlarge for the second look: the place with its neighbours.</summary>
    public static Box PieceAround(Box place)
    {
        var width = Math.Min(1, Math.Max(PieceWidth, place.Width * 1.5));
        var height = Math.Min(1, Math.Max(PieceHeight, place.Height * 1.8));
        var (x, y) = place.Middle;
        var left = Math.Clamp(x - (width / 2), 0, 1 - width);
        var top = Math.Clamp(y - (height / 2), 0, 1 - height);
        return new Box(left, top, left + width, top + height);
    }

    /// <summary>The whole width of the screen at the height of the place. It tells which row of a list an icon belongs to.</summary>
    public static Box RowAround(Box place)
    {
        var y = place.Middle.Y;
        var half = Math.Max(0.05, place.Height);
        return new Box(0, Math.Max(0, y - half), 1, Math.Min(1, y + half));
    }

    /// <summary>Where to point, or null when the two looks don't agree.</summary>
    /// <param name="first">The place on the whole picture.</param>
    /// <param name="second">What the enlarged piece showed, already as a place on the whole picture. Null when the control was not there.</param>
    public static Box? Agree(Box first, Box? second)
    {
        if (second is not { IsReal: true } sharp || !first.IsReal)
        {
            return null;
        }

        // The first look is a little off for small controls, and the second is exact. A place further away is another control.
        var near = first.Grow(Math.Max(0.012, first.Width * 0.5), Math.Max(0.016, first.Height * 0.5));
        return near.Has(sharp.Middle) || sharp.Has(first.Middle) ? sharp : null;
    }
}
