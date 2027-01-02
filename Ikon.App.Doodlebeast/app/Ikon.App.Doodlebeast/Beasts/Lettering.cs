/// <summary>A mark on the sheet that touches no other: a letter, one stroke of a pen, a whole creature.</summary>
/// <param name="Right">One past its last column, as <paramref name="Bottom"/> is one past its last row.</param>
/// <param name="Pen">How wide its strokes are, in pixels: the width of the pen for a letter, and far more for anything coloured in.</param>
/// <param name="Shape">Which squares of a grid of <see cref="Grid"/> by <see cref="Grid"/> over its box have ink, one bit each, row after row.</param>
public sealed record Mark(int Left, int Top, int Right, int Bottom, double Pen, ulong Shape)
{
    public const int Grid = 6;

    public int Width => Right - Left;

    public int Height => Bottom - Top;

    /// <summary>The mark that some pixels of a picture make.</summary>
    /// <param name="pixels">Where they are, each as row times width plus column.</param>
    public static Mark Of(IReadOnlyCollection<int> pixels, int width)
    {
        if (pixels.Count == 0)
        {
            return new Mark(0, 0, 0, 0, 0, 0);
        }

        var (left, top, right, bottom) = (int.MaxValue, int.MaxValue, -1, -1);

        foreach (var at in pixels)
        {
            (left, top, right, bottom) = (Math.Min(left, at % width), Math.Min(top, at / width), Math.Max(right, at % width), Math.Max(bottom, at / width));
        }

        // One empty pixel all around, so that the edge of the box counts as the edge of the mark
        var (w, h) = (right - left + 3, bottom - top + 3);
        var depth = new float[w * h];
        var shape = 0UL;

        foreach (var at in pixels)
        {
            var (x, y) = (at % width - left, at / width - top);
            depth[(y + 1) * w + x + 1] = float.MaxValue;
            shape |= 1UL << (y * Grid / (h - 2) * Grid + x * Grid / (w - 2));
        }

        // How far each pixel is from the mark's edge, counted along rows and columns: 1 on the edge itself
        for (var i = w + 1; i < depth.Length - w - 1; i++)
        {
            depth[i] = Math.Min(depth[i], Math.Min(depth[i - 1], depth[i - w]) + 1);
        }

        var edge = 0;

        for (var i = depth.Length - w - 2; i > w; i--)
        {
            depth[i] = Math.Min(depth[i], Math.Min(depth[i + 1], depth[i + w]) + 1);
            edge += depth[i] == 1 ? 1 : 0;
        }

        // A stroke has an edge on both sides of it, so its width is twice its area over the length of its edge. Where strokes cross, the deepest place would say more than the pen's width
        return new Mark(left, top, right + 1, bottom + 1, 2.0 * pixels.Count / Math.Max(1, edge), shape);
    }
}

/// <summary>
/// Tells writing from drawing by how the marks stand on the sheet. Letters are thin strokes of about one height that stand beside each other on a line,
/// and they differ from each other. Legs, spikes, teeth and petals stand in a row too, but one is like the next, and anything coloured in is no stroke.
/// </summary>
public static class Lettering
{
    public const int FewestLetters = 3;

    /// <summary>A stroke is at most this share of its mark's longer side wide.</summary>
    private const double WidestStroke = 0.34;

    /// <summary>The space between two letters or words, as a share of the taller one's height.</summary>
    private const double WidestSpace = 1.2;

    /// <summary>How far two neighbours' middles may be off the line, as a share of the taller one's height.</summary>
    private const double Offset = 0.6;

    /// <summary>How many times taller than its neighbour a letter may be: an l beside an o.</summary>
    private const double Taller = 2.6;

    /// <summary>How steeply a line of writing may run across the sheet.</summary>
    private const double Steepest = 0.6;

    /// <summary>How far a letter's middle may be off the straight line through all of them, as a share of the usual height.</summary>
    private const double Crooked = 0.45;

    /// <summary>Two marks whose grids differ in at most this many squares, and whose sizes are close, are the same thing drawn twice.</summary>
    private const int SameShape = 7;

    /// <summary>The lines of writing among some marks, each as the places of its marks in the list.</summary>
    public static IReadOnlyList<IReadOnlyList<int>> LinesOf(IReadOnlyList<Mark> marks)
    {
        var strokes = Enumerable.Range(0, marks.Count).Where(i => Math.Max(marks[i].Width, marks[i].Height) >= 5 && marks[i].Pen <= Math.Max(marks[i].Width, marks[i].Height) * WidestStroke).ToList();
        var lines = new List<IReadOnlyList<int>>();

        // Across the sheet, and down it for a sheet that lies on its side
        foreach (var isAcross in new[] { true, false })
        {
            var taken = lines.SelectMany(l => l).ToHashSet();
            var free = strokes.Where(i => !taken.Contains(i)).OrderBy(i => From(marks[i], isAcross)).ToList();
            var line = Enumerable.Range(0, free.Count).ToArray();

            for (var a = 0; a < free.Count; a++)
            {
                for (var b = a + 1; b < free.Count; b++)
                {
                    if (AreNeighbours(marks[free[a]], marks[free[b]], isAcross))
                    {
                        var (from, to) = (Root(line, a), Root(line, b));
                        line[from] = to;
                    }
                }
            }

            lines.AddRange(Enumerable.Range(0, free.Count).GroupBy(i => Root(line, i)).Select(g => g.Select(i => free[i]).ToList()).Where(g => IsWriting([.. g.Select(i => marks[i])], isAcross)));
        }

        return lines;
    }

    private static int Root(int[] line, int at)
    {
        while (line[at] != at)
        {
            at = line[at] = line[line[at]];
        }

        return at;
    }

    private static int From(Mark mark, bool isAcross) => isAcross ? mark.Left : mark.Top;

    private static int To(Mark mark, bool isAcross) => isAcross ? mark.Right : mark.Bottom;

    private static int Tall(Mark mark, bool isAcross) => isAcross ? mark.Height : mark.Width;

    private static double Middle(Mark mark, bool isAcross) => isAcross ? (mark.Top + mark.Bottom) / 2.0 : (mark.Left + mark.Right) / 2.0;

    private static double Along(Mark mark, bool isAcross) => (From(mark, isAcross) + To(mark, isAcross)) / 2.0;

    /// <summary>Whether two marks could be letters that stand beside each other, the first before the second.</summary>
    private static bool AreNeighbours(Mark first, Mark second, bool isAcross)
    {
        var (taller, shorter) = (Math.Max(Tall(first, isAcross), Tall(second, isAcross)), Math.Min(Tall(first, isAcross), Tall(second, isAcross)));
        var space = From(second, isAcross) - To(first, isAcross);
        var narrower = Math.Min(To(first, isAcross) - From(first, isAcross), To(second, isAcross) - From(second, isAcross));

        return taller <= shorter * Taller && space <= taller * WidestSpace && space >= -narrower * 0.5 && Math.Abs(Middle(first, isAcross) - Middle(second, isAcross)) <= taller * Offset;
    }

    private static bool IsWriting(IReadOnlyList<Mark> marks, bool isAcross)
    {
        if (marks.Count < FewestLetters)
        {
            return false;
        }

        // The straight line through their middles
        var (meanAlong, meanMiddle) = (marks.Average(m => Along(m, isAcross)), marks.Average(m => Middle(m, isAcross)));
        var spread = marks.Sum(m => (Along(m, isAcross) - meanAlong) * (Along(m, isAcross) - meanAlong));
        var slope = spread <= 0 ? 0 : marks.Sum(m => (Along(m, isAcross) - meanAlong) * (Middle(m, isAcross) - meanMiddle)) / spread;
        var usual = marks.Select(m => Tall(m, isAcross)).Order().ElementAt(marks.Count / 2);

        if (Math.Abs(slope) > Steepest || marks.Any(m => Math.Abs(Middle(m, isAcross) - meanMiddle - slope * (Along(m, isAcross) - meanAlong)) > usual * Crooked))
        {
            return false;
        }

        // The same thing several times is a row of legs or spikes. Letters differ
        return marks.Any(m => !AreAlike(m, marks[0]));
    }

    /// <summary>Whether two marks are the same thing drawn twice, also when one is the other seen in a mirror.</summary>
    public static bool AreAlike(Mark a, Mark b)
    {
        if (Math.Max(a.Width, b.Width) > Math.Min(a.Width, b.Width) * 1.5 + 2 || Math.Max(a.Height, b.Height) > Math.Min(a.Height, b.Height) * 1.5 + 2)
        {
            return false;
        }

        var mirrored = 0UL;

        for (var i = 0; i < Mark.Grid * Mark.Grid; i++)
        {
            if ((b.Shape >> i & 1) != 0)
            {
                mirrored |= 1UL << (i / Mark.Grid * Mark.Grid + Mark.Grid - 1 - i % Mark.Grid);
            }
        }

        return Math.Min(System.Numerics.BitOperations.PopCount(a.Shape ^ b.Shape), System.Numerics.BitOperations.PopCount(a.Shape ^ mirrored)) <= SameShape;
    }
}
