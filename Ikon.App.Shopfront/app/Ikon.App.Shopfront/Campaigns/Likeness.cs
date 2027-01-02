/// <summary>What a model changed that it shouldn't have.</summary>
public enum Mismatch
{
    Size,
    Shape,
    Colours,
}

/// <param name="Text">How much, for the log.</param>
public sealed record Difference(Mismatch Kind, string Text);

/// <summary>
/// Compares a product that a model has touched with the one in the photo. The model is only asked to take away the room behind clear glass, so whatever else changed means
/// that the result is thrown away and the photo's own pixels are used.
/// </summary>
public static class Likeness
{
    /// <summary>How much of the two outlines has to be the same.</summary>
    private const double LeastOverlap = 0.93;

    /// <summary>How far the colours of what isn't clear may have moved, on average, from 0 to 1.</summary>
    private const double MostDrift = 0.09;

    /// <summary>Lighter than this counts as the white that the model was asked to put behind the glass.</summary>
    private const byte White = 236;

    /// <param name="photo">The product cut out of the photo.</param>
    /// <param name="cleaned">The same part of the photo from the model, with white behind the product.</param>
    /// <returns>Null when the product is the same.</returns>
    public static Difference? Compare(Pixels photo, Pixels cleaned)
    {
        if (photo.Width != cleaned.Width || photo.Height != cleaned.Height)
        {
            return new Difference(Mismatch.Size, "The size changed.");
        }

        var outline = Outline(cleaned);
        var (both, either) = (0, 0);

        for (var i = 0; i < outline.Length; i++)
        {
            var isIn = photo.Rgba[i * 4 + 3] >= 128;
            both += isIn && outline[i] ? 1 : 0;
            either += isIn || outline[i] ? 1 : 0;
        }

        if (either == 0 || (double)both / either < LeastOverlap)
        {
            return new Difference(Mismatch.Shape, $"The shape changed: {(either == 0 ? 0 : (double)both / either):0.00} of the outlines is the same.");
        }

        var (drift, count) = (0.0, 0);

        for (var i = 0; i < outline.Length; i++)
        {
            // What the photo shows in a strong or dark colour is the product itself, not the room behind it
            if (photo.Rgba[i * 4 + 3] >= 250 && IsSolid(cleaned.Rgba, i * 4))
            {
                drift += Distance(photo.Rgba, cleaned.Rgba, i * 4);
                count++;
            }
        }

        return count > 0 && drift / count > MostDrift ? new Difference(Mismatch.Colours, $"The colours changed by {drift / count:0.00}.") : null;
    }

    /// <summary>Makes the glass clear: what the model left white can be seen through, and what is the same in both pictures keeps the photo's pixels.</summary>
    public static Pixels Clear(Pixels photo, Pixels cleaned)
    {
        var result = new byte[photo.Rgba.Length];

        for (var i = 0; i < result.Length; i += 4)
        {
            var edge = photo.Rgba[i + 3];

            if (edge == 0)
            {
                continue;
            }

            var (r, g, b) = (cleaned.Rgba[i], cleaned.Rgba[i + 1], cleaned.Rgba[i + 2]);
            var light = Math.Min(r, Math.Min(g, b));
            var same = Math.Clamp(1 - Distance(photo.Rgba, cleaned.Rgba, i) / 0.12, 0, 1);

            // White on glass is a reflection, which stays a little. The same white in the photo and in the clean picture is a label or a highlight
            var alpha = Math.Max(1 - light / 255.0, light >= White ? 0.1 + same * 0.75 : same);

            if (same > 0.6)
            {
                photo.Rgba.AsSpan(i, 3).CopyTo(result.AsSpan(i));
            }
            else
            {
                result[i] = WithoutWhite(r, alpha);
                result[i + 1] = WithoutWhite(g, alpha);
                result[i + 2] = WithoutWhite(b, alpha);
            }

            result[i + 3] = (byte)(alpha * edge);
        }

        return new Pixels(result, photo.Width, photo.Height);
    }

    /// <summary>The product in front of orange and blue squares, which show clearly which parts can be seen through.</summary>
    public static Pixels OnSquares(Pixels product)
    {
        var result = new byte[product.Rgba.Length];
        var size = Math.Max(1, Math.Max(product.Width, product.Height) / 12);

        for (var i = 0; i < result.Length; i += 4)
        {
            var at = i / 4;
            var isBlue = (at % product.Width / size + at / product.Width / size) % 2 == 0;
            ReadOnlySpan<byte> behind = isBlue ? [20, 90, 230] : [255, 140, 0];
            var alpha = product.Rgba[i + 3] / 255.0;

            for (var c = 0; c < 3; c++)
            {
                result[i + c] = (byte)(product.Rgba[i + c] * alpha + behind[c] * (1 - alpha));
            }

            result[i + 3] = 255;
        }

        return new Pixels(result, product.Width, product.Height);
    }

    /// <summary>The colour that gives this one when it lies on white with an alpha.</summary>
    private static byte WithoutWhite(byte colour, double alpha) => (byte)Math.Clamp((colour - 255 * (1 - alpha)) / Math.Max(alpha, 0.02), 0, 255);

    private static bool IsSolid(byte[] rgba, int at)
    {
        var (r, g, b) = (rgba[at], rgba[at + 1], rgba[at + 2]);
        return Math.Max(r, Math.Max(g, b)) < 110 || Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) > 70;
    }

    private static double Distance(byte[] a, byte[] b, int at) => (Math.Abs(a[at] - b[at]) + Math.Abs(a[at + 1] - b[at + 1]) + Math.Abs(a[at + 2] - b[at + 2])) / 765.0;

    /// <summary>What isn't white, with everything inside it: in each row and column from the first to the last pixel that isn't white.</summary>
    private static bool[] Outline(Pixels picture)
    {
        var (width, height) = (picture.Width, picture.Height);
        var across = new bool[width * height];
        var down = new bool[width * height];
        Span(height, width, 1, width, across);
        Span(width, 1, width, height, down);
        return [.. across.Zip(down, (a, d) => a && d)];

        void Span(int lines, int lineStep, int step, int length, bool[] to)
        {
            for (var line = 0; line < lines; line++)
            {
                var start = line * lineStep;
                var (first, last) = (0, length - 1);

                while (first < length && IsWhite(start + first * step))
                {
                    first++;
                }

                while (last > first && IsWhite(start + last * step))
                {
                    last--;
                }

                for (var i = first; i <= last && first < length; i++)
                {
                    to[start + i * step] = true;
                }
            }
        }

        bool IsWhite(int at) => Math.Min(picture.Rgba[at * 4], Math.Min(picture.Rgba[at * 4 + 1], picture.Rgba[at * 4 + 2])) >= White;
    }
}
