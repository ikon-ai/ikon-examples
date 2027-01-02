/// <summary>Straight RGBA pixels, rows from top to bottom.</summary>
public sealed record Pixels(byte[] Rgba, int Width, int Height)
{
    public byte AlphaAt(int x, int y) => Rgba[(y * Width + x) * 4 + 3];

    /// <summary>A part of the picture at another size.</summary>
    /// <param name="part">In fractions.</param>
    public Pixels Take(Area part, int width, int height)
    {
        var to = new byte[width * height * 4];
        var (left, top) = (part.Left * Width, part.Top * Height);
        var (stepX, stepY) = ((part.Right - part.Left) * Width / width, (part.Bottom - part.Top) * Height / height);

        for (var y = 0; y < height; y++)
        {
            var fromY = Math.Clamp(top + (y + 0.5) * stepY - 0.5, 0, Height - 1);
            var (y0, y1) = ((int)fromY, Math.Min((int)fromY + 1, Height - 1));

            for (var x = 0; x < width; x++)
            {
                var fromX = Math.Clamp(left + (x + 0.5) * stepX - 0.5, 0, Width - 1);
                var (x0, x1) = ((int)fromX, Math.Min((int)fromX + 1, Width - 1));

                for (var c = 0; c < 4; c++)
                {
                    var upper = Rgba[(y0 * Width + x0) * 4 + c] * (1 - (fromX - x0)) + Rgba[(y0 * Width + x1) * 4 + c] * (fromX - x0);
                    var lower = Rgba[(y1 * Width + x0) * 4 + c] * (1 - (fromX - x0)) + Rgba[(y1 * Width + x1) * 4 + c] * (fromX - x0);
                    to[(y * width + x) * 4 + c] = (byte)Math.Round(upper * (1 - (fromY - y0)) + lower * (fromY - y0));
                }
            }
        }

        return new Pixels(to, width, height);
    }
}

/// <summary>
/// Lifts the product out of a photo. A model says which pixels are the product, and everything after that is arithmetic on the photo's own pixels:
/// nothing is painted, apart from the outermost edge, which takes the colour of the product beside it so that no rim of the old background stays.
/// </summary>
/// <param name="Product">The product on nothing, cropped to its size.</param>
/// <param name="Box">Where it was in the photo.</param>
/// <param name="Foot">Where it touches the table, in fractions of its width.</param>
/// <param name="CutOff">How much of the photo's nearest edge the product runs into, from 0 to 1 of its own width or height.</param>
/// <param name="Colour">Its most common strong colour.</param>
public sealed record CutOut(Pixels Product, Area Box, Span Foot, double CutOff, Colour Colour)
{
    /// <summary>A part that is smaller than this share of the product is a speck or a hole that the model left by mistake.</summary>
    private const double Speck = 0.006;

    /// <summary>A mask with less than this share of the photo is no product.</summary>
    private const double Smallest = 0.004;

    /// <summary>Two cuts of one thing whose sizes are this close show the same.</summary>
    private const double AsGoodAsSame = 0.97;

    private const byte Inside = 250;

    /// <summary>How many of its pixels can be seen.</summary>
    public int Size { get; } = Enumerable.Range(0, Product.Width * Product.Height).Count(i => Product.Rgba[i * 4 + 3] >= 128);

    /// <summary>The cuts that aren't nearly the same, the largest first.</summary>
    public static IReadOnlyList<CutOut> Different(IEnumerable<CutOut> cuts)
    {
        var kept = new List<CutOut>();

        foreach (var cut in cuts.OrderByDescending(c => c.Size))
        {
            if (kept.Count == 0 || cut.Size < kept[^1].Size * AsGoodAsSame)
            {
                kept.Add(cut);
            }
        }

        return kept;
    }

    /// <param name="masks">One value for each pixel of the photo, for each object the model found.</param>
    /// <param name="where">Where the product was seen. Objects that are mostly outside it are something else.</param>
    /// <param name="isFurry">Keeps the hairs at the edge. Other products get a clean edge.</param>
    /// <returns>Null when nothing useful is left.</returns>
    public static CutOut? Of(Pixels photo, IReadOnlyList<byte[]> masks, Area where, bool isFurry)
    {
        var (width, height) = (photo.Width, photo.Height);
        var near = where.Grow(0.08);
        var chosen = masks.Where(m => BoxOf(m, width, height) is { } box && ShareInside(m, width, height, near) > 0.7 && box.Size > Smallest).ToList();

        if (chosen.Count == 0)
        {
            return null;
        }

        var mask = new byte[width * height];

        foreach (var one in chosen)
        {
            for (var i = 0; i < mask.Length; i++)
            {
                mask[i] = one[i] >= 128 ? (byte)255 : mask[i];
            }
        }

        var area = mask.Count(m => m > 0);
        Fill(mask, width, height, isHole: false, (int)(area * Speck));
        Fill(mask, width, height, isHole: true, (int)(area * Speck));

        if (BoxOf(mask, width, height) is not { } whole || mask.Count(m => m > 0) < Smallest * mask.Length)
        {
            return null;
        }

        var cutOff = CutOffOf(mask, width, height, whole);
        return Crop(photo, mask, whole, cutOff, isFurry);
    }

    private static CutOut Crop(Pixels photo, byte[] mask, Area whole, double cutOff, bool isFurry)
    {
        // Room for the hairs that the model left out
        var margin = isFurry ? Math.Max(photo.Width, photo.Height) / 60 : 6;
        var (width, height) = (photo.Width, photo.Height);
        var left = Math.Max(0, (int)(whole.Left * width) - margin);
        var top = Math.Max(0, (int)(whole.Top * height) - margin);
        var right = Math.Min(width, (int)Math.Ceiling(whole.Right * width) + margin);
        var bottom = Math.Min(height, (int)Math.Ceiling(whole.Bottom * height) + margin);
        var (w, h) = (right - left, bottom - top);
        var product = new Pixels(new byte[w * h * 4], w, h);
        var part = new byte[w * h];

        for (var y = 0; y < h; y++)
        {
            var from = (y + top) * width + left;
            photo.Rgba.AsSpan(from * 4, w * 4).CopyTo(product.Rgba.AsSpan(y * w * 4));
            mask.AsSpan(from, w).CopyTo(part.AsSpan(y * w));
        }

        var alpha = isFurry ? Hairs(part, product) : Clean(part, w, h);

        for (var i = 0; i < alpha.Length; i++)
        {
            product.Rgba[i * 4 + 3] = alpha[i];
        }

        Unrim(product);
        return new CutOut(product, new Area((double)left / width, (double)top / height, (double)right / width, (double)bottom / height), FootOf(product), cutOff, ColourOf(product));
    }

    /// <summary>The bounds of what is set in a mask, in fractions.</summary>
    private static Area? BoxOf(byte[] mask, int width, int height)
    {
        var (left, top, right, bottom) = (width, height, -1, -1);

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (mask[y * width + x] >= 128)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = y;
                }
            }
        }

        return right < 0 ? null : new Area((double)left / width, (double)top / height, (right + 1.0) / width, (bottom + 1.0) / height);
    }

    private static double ShareInside(byte[] mask, int width, int height, Area area)
    {
        var (all, inside) = (0, 0);

        for (var i = 0; i < mask.Length; i++)
        {
            if (mask[i] < 128)
            {
                continue;
            }

            var (x, y) = ((i % width + 0.5) / width, (i / width + 0.5) / height);
            all++;
            inside += x >= area.Left && x <= area.Right && y >= area.Top && y <= area.Bottom ? 1 : 0;
        }

        return all == 0 ? 0 : (double)inside / all;
    }

    /// <summary>Removes specks, or fills holes, up to a size. The see-through hole of a handle is larger than that and stays.</summary>
    private static void Fill(byte[] mask, int width, int height, bool isHole, int upTo)
    {
        var wanted = isHole ? (byte)0 : (byte)255;
        var seen = new bool[mask.Length];
        var queue = new Queue<int>();
        var part = new List<int>();

        for (var start = 0; start < mask.Length; start++)
        {
            if (seen[start] || mask[start] != wanted)
            {
                continue;
            }

            part.Clear();
            queue.Enqueue(start);
            seen[start] = true;

            while (queue.TryDequeue(out var at))
            {
                if (part.Count <= upTo)
                {
                    part.Add(at);
                }

                var x = at % width;
                Look(at - width, at >= width);
                Look(at + width, at + width < mask.Length);
                Look(at - 1, x > 0);
                Look(at + 1, x < width - 1);
            }

            if (part.Count <= upTo)
            {
                foreach (var at in part)
                {
                    mask[at] = (byte)(255 - wanted);
                }
            }
        }

        void Look(int at, bool isInPhoto)
        {
            if (isInPhoto && !seen[at] && mask[at] == wanted)
            {
                seen[at] = true;
                queue.Enqueue(at);
            }
        }
    }

    private static double CutOffOf(byte[] mask, int width, int height, Area box)
    {
        const int Edge = 2;
        var rows = Enumerable.Range(0, height).ToList();
        var columns = Enumerable.Range(0, width).ToList();
        var across = (box.Right - box.Left) * width;
        var down = (box.Bottom - box.Top) * height;
        return new[]
        {
            rows.Count(y => mask[y * width + Edge] > 0) / down,
            rows.Count(y => mask[y * width + width - 1 - Edge] > 0) / down,
            columns.Count(x => mask[Edge * width + x] > 0) / across,
            columns.Count(x => mask[(height - 1 - Edge) * width + x] > 0) / across,
        }.Max();
    }

    /// <summary>A smooth edge, a little inside the model's stair-stepped one.</summary>
    private static byte[] Clean(byte[] mask, int width, int height)
    {
        var soft = Blur(Blur([.. mask.Select(m => m / 255f)], width, height, 2), width, height, 1);
        return [.. soft.Select(s => (byte)(Smooth((s - 0.42f) / 0.36f) * 255))];
    }

    /// <summary>
    /// Follows the hairs in the photo out of the model's edge, with a guided filter (He, Sun and Tang): near the edge the mask becomes a straight function of the photo's brightness.
    /// </summary>
    private static byte[] Hairs(byte[] mask, Pixels photo)
    {
        var (width, height) = (photo.Width, photo.Height);
        var reach = Math.Max(4, Math.Max(width, height) / 110);
        var guide = new float[mask.Length];
        var hard = new float[mask.Length];

        for (var i = 0; i < mask.Length; i++)
        {
            guide[i] = (0.299f * photo.Rgba[i * 4] + 0.587f * photo.Rgba[i * 4 + 1] + 0.114f * photo.Rgba[i * 4 + 2]) / 255f;
            hard[i] = mask[i] / 255f;
        }

        var meanGuide = Blur(guide, width, height, reach);
        var meanMask = Blur(hard, width, height, reach);
        var slope = Blur([.. guide.Zip(hard, (g, m) => g * m)], width, height, reach);
        var spread = Blur([.. guide.Select(g => g * g)], width, height, reach);

        for (var i = 0; i < mask.Length; i++)
        {
            slope[i] = (slope[i] - meanGuide[i] * meanMask[i]) / (spread[i] - meanGuide[i] * meanGuide[i] + 0.0004f);
            spread[i] = meanMask[i] - slope[i] * meanGuide[i];
        }

        slope = Blur(slope, width, height, reach);
        spread = Blur(spread, width, height, reach);
        var alpha = new byte[mask.Length];

        for (var i = 0; i < mask.Length; i++)
        {
            // Well inside and well outside nothing is uncertain
            var value = meanMask[i] switch { > 0.985f => 1, < 0.05f => 0, _ => Smooth((slope[i] * guide[i] + spread[i] - 0.18f) / 0.62f) };
            alpha[i] = (byte)(value * 255);
        }

        return alpha;
    }

    /// <summary>Gives the half-clear edge the colour of the nearest whole pixel of the product.</summary>
    private static void Unrim(Pixels product)
    {
        var (rgba, width, height) = (product.Rgba, product.Width, product.Height);
        var from = new int[width * height];
        var queue = new Queue<int>();
        Array.Fill(from, -1);

        for (var i = 0; i < from.Length; i++)
        {
            if (rgba[i * 4 + 3] >= Inside)
            {
                from[i] = i;
                queue.Enqueue(i);
            }
        }

        while (queue.TryDequeue(out var at))
        {
            var x = at % width;
            Reach(at - width, at >= width, from[at]);
            Reach(at + width, at + width < from.Length, from[at]);
            Reach(at - 1, x > 0, from[at]);
            Reach(at + 1, x < width - 1, from[at]);
        }

        void Reach(int at, bool isInside, int source)
        {
            if (!isInside || from[at] >= 0)
            {
                return;
            }

            from[at] = source;
            rgba.AsSpan(source * 4, 3).CopyTo(rgba.AsSpan(at * 4));

            // Pixels that can't be seen need a colour only beside those that can, where a smaller copy mixes them
            if (rgba[at * 4 + 3] > 0)
            {
                queue.Enqueue(at);
            }
        }
    }

    private static Span FootOf(Pixels product)
    {
        var lowest = Enumerable.Range(0, product.Height).LastOrDefault(y => Enumerable.Range(0, product.Width).Any(x => product.AlphaAt(x, y) >= 128));
        var from = Math.Max(0, lowest - product.Height / 25);
        var columns = Enumerable.Range(0, product.Width).Where(x => Enumerable.Range(from, lowest - from + 1).Any(y => product.AlphaAt(x, y) >= 128)).ToList();
        return columns.Count == 0 ? new Span(0, 1) : new Span((double)columns[0] / product.Width, (columns[^1] + 1.0) / product.Width);
    }

    /// <summary>The most common colour, where a strong one counts more than a grey one.</summary>
    private static Colour ColourOf(Pixels product)
    {
        var bins = new Dictionary<int, (double Weight, double R, double G, double B)>();

        for (var i = 0; i < product.Rgba.Length; i += 4 * 7)
        {
            if (product.Rgba[i + 3] < Inside)
            {
                continue;
            }

            var (r, g, b) = (product.Rgba[i], product.Rgba[i + 1], product.Rgba[i + 2]);
            var strength = (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b))) / 255.0;
            var weight = 0.08 + strength * strength * 3;
            var bin = (r >> 5 << 6) | (g >> 5 << 3) | (b >> 5);
            var sum = bins.GetValueOrDefault(bin);
            bins[bin] = (sum.Weight + weight, sum.R + r * weight, sum.G + g * weight, sum.B + b * weight);
        }

        if (bins.Count == 0)
        {
            return new Colour(128, 128, 128);
        }

        var most = bins.Values.MaxBy(b => b.Weight);
        return new Colour((byte)(most.R / most.Weight), (byte)(most.G / most.Weight), (byte)(most.B / most.Weight));
    }

    private static float Smooth(float x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }

    /// <summary>The mean of a square around each pixel.</summary>
    private static float[] Blur(float[] from, int width, int height, int reach)
    {
        var rows = new float[from.Length];
        var to = new float[from.Length];

        for (var y = 0; y < height; y++)
        {
            Run(from, rows, y * width, 1, width, reach);
        }

        for (var x = 0; x < width; x++)
        {
            Run(rows, to, x, width, height, reach);
        }

        return to;
    }

    private static void Run(float[] from, float[] to, int start, int step, int count, int reach)
    {
        var sum = 0.0;

        for (var i = 0; i <= Math.Min(reach, count - 1); i++)
        {
            sum += from[start + i * step];
        }

        for (var i = 0; i < count; i++)
        {
            var (first, last) = (Math.Max(0, i - reach), Math.Min(count - 1, i + reach));
            to[start + i * step] = (float)(sum / (last - first + 1));

            if (i + reach + 1 < count)
            {
                sum += from[start + (i + reach + 1) * step];
            }

            if (i - reach >= 0)
            {
                sum -= from[start + (i - reach) * step];
            }
        }
    }
}
