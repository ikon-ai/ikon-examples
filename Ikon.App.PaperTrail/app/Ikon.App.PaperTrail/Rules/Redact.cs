/// <summary>What is done about a card number before a picture is kept.</summary>
public enum Cover
{
    /// <summary>The model saw no card number and copied none: the picture is kept as it is.</summary>
    Nothing,

    /// <summary>The model said where the card number is: that part is painted over.</summary>
    Bar,

    /// <summary>There is a card number, or there may be one, and nobody knows where: the picture is not kept. The receipt's figures are.</summary>
    NoPicture,
}

/// <summary>Paints over the part of a picture where a card number is printed, before the picture is kept.</summary>
public static class Redact
{
    /// <summary>
    /// Decides what happens to a picture. It fails safe: a box that is not a box means that the model saw a card number that can't be placed,
    /// and a card number in the copied text without a box means that one is printed where nobody painted. In both cases the picture is not kept.
    /// </summary>
    /// <param name="corners">The model's box for the card number: empty when it saw none.</param>
    /// <param name="isInText">The model copied a card number into a word or a figure (<see cref="Reading.HoldsCardNumber"/>).</param>
    public static (Cover How, Box? Where) Decide(IReadOnlyList<int>? corners, bool isInText) =>
        corners is not { Count: > 0 } ? (isInText ? Cover.NoPicture : Cover.Nothing, null)
        : Box.Around(corners) is { } box ? (Cover.Bar, box)
        : (Cover.NoPicture, null);

    /// <summary>How much wider than the model's box the black bar is on each side, as a fraction of the picture. A model's box is rarely exact.</summary>
    public const double Margin = 0.02;

    /// <summary>Fills the box, and a margin round it, with black. Pixels outside it are not touched.</summary>
    /// <param name="rgba">Four bytes for each pixel, rows from the top.</param>
    public static void Paint(byte[] rgba, int width, int height, Box box)
    {
        if (rgba.Length != width * height * 4)
        {
            throw new ArgumentException("The pixels are not of the stated size");
        }

        var left = Math.Clamp(Floor((box.X - Margin) * width), 0, width);
        var right = Math.Clamp(Ceiling((box.X + box.W + Margin) * width), 0, width);
        var top = Math.Clamp(Floor((box.Y - Margin) * height), 0, height);
        var bottom = Math.Clamp(Ceiling((box.Y + box.H + Margin) * height), 0, height);

        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                var at = (y * width + x) * 4;
                (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (0, 0, 0, 255);
            }
        }
    }

    // 0.62 × 100 is 62.00000000000001 in a double, which must not paint a 63rd column
    private static int Floor(double edge) => (int)Math.Floor(edge + 1e-9);

    private static int Ceiling(double edge) => (int)Math.Ceiling(edge - 1e-9);
}
