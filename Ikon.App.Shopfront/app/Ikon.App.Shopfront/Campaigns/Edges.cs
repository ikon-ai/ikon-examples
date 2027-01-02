/// <summary>Where the empty surface of a scene is, so that the product stands on it.</summary>
public static class Edges
{
    /// <summary>Puts right what a model measured badly: a surface that is too thin to stand on, or so high that the product would leave the picture.</summary>
    /// <param name="far">In fractions of the height.</param>
    public static (double Far, double Near) Of(double far, double near, Angle angle)
    {
        if (angle == Angle.Above)
        {
            return (0, 1);
        }

        near = near is > 0.7 and <= 1 ? near : 1;
        far = far is > 0.3 and < 0.88 ? far : 0.66;
        return (Math.Min(far, near - 0.1), near);
    }
}
