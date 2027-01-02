/// <summary>Why a picture gave no creature.</summary>
public enum NoCut
{
    /// <summary>No sheet of paper, or any plain light ground, was found.</summary>
    NoPaper,

    /// <summary>The paper is empty, what is on it is too small to see, or it runs over the edge of the sheet, so that nothing whole is left.</summary>
    NoDrawing,

    /// <summary>The sheet holds writing and nothing else.</summary>
    OnlyWriting,
}

/// <summary>
/// Cuts a drawing out of a photo of a sheet of paper. No model takes part: the paper is the large light area, the drawing is what is on it and is
/// enclosed by it, and everything outside the paper (a table, a hand that holds the sheet) is left behind. Writing stays on the sheet too
/// (<see cref="Lettering"/>), unless it is written on the creature. The creature's pixels are the photo's own, made even by dividing by the colour
/// of the paper beside them.
/// </summary>
/// <param name="Beast">The drawing on nothing, cropped to its size, with a narrow rim of paper around it as scissors would leave.</param>
/// <param name="Solid">One value for each pixel of <paramref name="Beast"/>: 255 where the creature is.</param>
/// <param name="Share">How much of the photo the drawing covers, from 0 to 1.</param>
/// <param name="RimWidth">How many pixels wide the rim of paper is.</param>
public sealed record PaperCut(Pixels Beast, byte[] Solid, double Share, int RimWidth)
{
    /// <summary>The longest side that is worked on. A creature is never shown larger than this.</summary>
    public const int Longest = 1000;

    /// <summary>The brightest tenth of a photo must be at least this light, or there is no paper in it.</summary>
    private const double DarkestPaper = 0.42;

    /// <summary>A pixel this much darker than the paper around it is drawn on. Pencil is faint, and JPEG noise is about 0.04.</summary>
    private const double Ink = 0.86;

    /// <summary>The paper must fill this share of the photo.</summary>
    private const double SmallestPaper = 0.16;

    /// <summary>A drawing smaller than this share of the photo is a speck.</summary>
    private const double SmallestDrawing = 0.004;

    /// <summary>Marks smaller than this share of the photo are dust.</summary>
    private const double Dust = 0.00012;

    /// <summary>Other marks belong to the creature when they are inside its box, grown by this share of it.</summary>
    private const double Near = 0.15;

    /// <summary>The rim of paper, as a share of the creature's longer side.</summary>
    private const double Rim = 0.014;

    /// <summary>A line that a loose hand left open is closed when the gap is at most twice this share of the creature's longer side.</summary>
    private const double Gap = 0.012;

    /// <summary>A mark this near the creature, as a share of the mark's own longer side, is a piece of it that the pen didn't join: a leg, a spike.</summary>
    private const double Joined = 0.3;

    private const byte PaperWhite = 250;

    /// <summary>The sheet, with what lies on it, fills at least this share of its convex hull. Photographed sheets give 0.99, also with a thumb on them, and the light parts of a room far less.</summary>
    private const double LeastSolid = 0.86;

    /// <summary>How many times smaller the picture is on which the light is worked out.</summary>
    private const int Coarse = 4;

    public static (PaperCut? Cut, NoCut? Why) Of(Pixels photo)
    {
        photo = photo.Shrink(Longest);
        var (width, height) = (photo.Width, photo.Height);
        var count = width * height;
        var white = new float[count];

        for (var i = 0; i < count; i++)
        {
            // The lowest channel is low for dark ink and for any strong colour alike
            white[i] = Math.Min(photo.Rgba[i * 4], Math.Min(photo.Rgba[i * 4 + 1], photo.Rgba[i * 4 + 2])) / 255f;
        }

        var bright = Percentile(white, 0.9);

        if (bright < DarkestPaper)
        {
            return (null, NoCut.NoPaper);
        }

        // The light falls unevenly on a photographed sheet, so paper is judged against the paper near it: twice, the second time without the ink.
        // Light changes slowly across a sheet, so it is worked out on a picture a quarter of the size
        var small = photo.Shrink(Math.Max(1, Math.Max(width, height) / Coarse));
        var (smallWidth, smallHeight) = (small.Width, small.Height);
        var smallWhite = new float[smallWidth * smallHeight];
        var chosen = new bool[smallWhite.Length];

        for (var i = 0; i < smallWhite.Length; i++)
        {
            smallWhite[i] = Math.Min(small.Rgba[i * 4], Math.Min(small.Rgba[i * 4 + 1], small.Rgba[i * 4 + 2])) / 255f;
            chosen[i] = smallWhite[i] > bright * 0.55f;
        }

        var reach = Math.Max(2, Math.Max(smallWidth, smallHeight) / 9);
        var near = PaperNear(smallWhite, chosen, smallWidth, smallHeight, reach, bright);

        for (var i = 0; i < smallWhite.Length; i++)
        {
            chosen[i] = smallWhite[i] > near[i] * 0.8f;
        }

        near = PaperNear(smallWhite, chosen, smallWidth, smallHeight, reach, bright);
        var light = new bool[count];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var beside = Sample(near, smallWidth, smallHeight, (x + 0.5) * smallWidth / width, (y + 0.5) * smallHeight / height);
                light[y * width + x] = white[y * width + x] > beside * Ink && beside > bright * 0.45f;
            }
        }

        var paper = Largest(light, width, height, out var paperSize);

        if (paperSize < count * SmallestPaper)
        {
            return (null, NoCut.NoPaper);
        }

        // What is not paper and reaches the edge of the photo is around the sheet or holds it. What the paper encloses is drawn on it
        var outside = FromEdges(paper, width, height);
        var drawn = new bool[count];

        // A sheet of paper has straight edges, so it and what lies on it fill most of the shape a rubber band around them would have.
        // Light walls, windows and bedclothes in a photograph don't
        var sheet = new bool[count];

        for (var i = 0; i < count; i++)
        {
            sheet[i] = !outside[i];
        }

        if (Solidity(sheet, width, height) < LeastSolid)
        {
            return (null, NoCut.NoPaper);
        }

        for (var i = 0; i < count; i++)
        {
            drawn[i] = !paper[i] && !outside[i];
        }

        var parts = Parts(drawn, width, height).Where(p => p.Count >= Math.Max(6, count * Dust)).OrderByDescending(p => p.Count).ToList();

        if (parts.Count == 0)
        {
            return (null, NoCut.NoDrawing);
        }

        // Writing is no creature and no part of one: the largest thing that isn't written is the creature
        // Paper that a line encloses came with the line, and is left out here: the inside of an O is no ink
        var marks = parts.Select(p => Mark.Of([.. p.Pixels.Where(at => !light[at])], width)).ToList();
        var written = Lettering.LinesOf(marks);
        var letters = written.SelectMany(line => line).ToHashSet();
        var main = Enumerable.Range(0, parts.Count).Where(i => !letters.Contains(i)).Select(i => parts[i]).FirstOrDefault();

        if (main == null)
        {
            return (null, NoCut.OnlyWriting);
        }

        // A row of marks that all but touch the creature, or that it surrounds, is its own: legs the pen didn't join, the number on its jersey
        if (written.Count > 0)
        {
            var mainInk = new bool[count];

            foreach (var at in main.Pixels)
            {
                mainInk[at] = true;
            }

            var longest = written.Max(line => line.Max(i => Math.Max(marks[i].Width, marks[i].Height)));
            var fromMain = DistanceFrom(mainInk, width, height, (int)(longest * Joined) + 2);

            foreach (var line in written.Where(line => line.Count(i => IsPartOf(parts[i], marks[i])) * 2 >= line.Count))
            {
                letters.ExceptWith(line);
            }

            bool IsPartOf(Part part, Mark mark) =>
                part.Pixels.Min(at => fromMain[at]) <= Math.Max(3, Math.Max(mark.Width, mark.Height) * Joined) || IsAround(mainInk, width, height, (mark.Left + mark.Right) / 2, (mark.Top + mark.Bottom) / 2);
        }

        var (growX, growY) = ((main.Right - main.Left) * Near + 4, (main.Bottom - main.Top) * Near + 4);
        var ink = new bool[count];

        foreach (var part in parts.Where((p, i) => !letters.Contains(i) && p.Left >= main.Left - growX && p.Right <= main.Right + growX && p.Top >= main.Top - growY && p.Bottom <= main.Bottom + growY))
        {
            foreach (var at in part.Pixels)
            {
                ink[at] = true;
            }
        }

        // Paper inside a closed line is the creature's own: a white belly stays white
        var body = Enclosed(ink, width, height, Math.Max(2, (int)Math.Round(Math.Max(main.Right - main.Left, main.Bottom - main.Top) * Gap)));
        var size = 0;
        var (left, top, right, bottom) = (width, height, -1, -1);

        for (var i = 0; i < count; i++)
        {

            if (body[i])
            {
                size++;
                var (x, y) = (i % width, i / width);
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
            }
        }

        if (size < count * SmallestDrawing)
        {
            return (null, letters.Count > 0 ? NoCut.OnlyWriting : NoCut.NoDrawing);
        }

        var rim = Math.Max(3, (int)Math.Round(Math.Max(right - left, bottom - top) * Rim));
        var margin = rim + 2;
        (left, top, right, bottom) = (left - margin, top - margin, right + margin + 1, bottom + margin + 1);
        var (w, h) = (right - left, bottom - top);
        var beast = new byte[w * h * 4];
        var solid = new byte[w * h];
        var inside = new bool[w * h];

        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var (fromX, fromY) = (x + left, y + top);
                inside[y * w + x] = fromX >= 0 && fromY >= 0 && fromX < width && fromY < height && body[fromY * width + fromX];
            }
        }

        var distance = DistanceFrom(inside, w, h, rim + 2);

        // The colour of the paper beside each pixel, from the small picture's pixels that are paper
        for (var i = 0; i < chosen.Length; i++)
        {
            var (x, y) = (Math.Min(width - 1, (int)((i % smallWidth + 0.5) * width / smallWidth)), Math.Min(height - 1, (int)((i / smallWidth + 0.5) * height / smallHeight)));
            chosen[i] = paper[y * width + x] && smallWhite[i] > near[i] * Ink;
        }

        var colours = new float[3][];

        for (var c = 0; c < 3; c++)
        {
            var channel = new float[chosen.Length];

            for (var i = 0; i < channel.Length; i++)
            {
                channel[i] = small.Rgba[i * 4 + c] / 255f;
            }

            colours[c] = PaperNear(channel, chosen, smallWidth, smallHeight, reach, bright);
        }

        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var to = y * w + x;
                var alpha = Math.Clamp(rim + 0.5f - distance[to], 0, 1);

                if (alpha <= 0)
                {
                    continue;
                }

                var (fromX, fromY) = (x + left, y + top);
                var isInPhoto = fromX >= 0 && fromY >= 0 && fromX < width && fromY < height;
                var from = isInPhoto ? fromY * width + fromX : -1;

                // The rim is paper. Where the sheet ends before the rim does, it is plain white
                var isOwn = from >= 0 && (inside[to] || paper[from]);

                for (var c = 0; c < 3; c++)
                {
                    var beside = isOwn ? Sample(colours[c], smallWidth, smallHeight, (fromX + 0.5) * smallWidth / width, (fromY + 0.5) * smallHeight / height) : 1;
                    beast[to * 4 + c] = isOwn ? (byte)Math.Clamp(photo.Rgba[from * 4 + c] / 255f / Math.Max(0.05f, beside) * PaperWhite, 0, 255) : PaperWhite;
                }

                beast[to * 4 + 3] = (byte)(alpha * 255);
                solid[to] = alpha >= 0.5f ? (byte)255 : (byte)0;
            }
        }

        return (new PaperCut(new Pixels(beast, w, h), solid, (double)size / count, rim), null);
    }

    /// <summary>
    /// The same cut-out without what a second look called writing beside the creature. A look only points, and its boxes are rough: a piece goes
    /// when it is loose and a box touches it. A box that holds the creature, or whose middle is on it, points at nothing, so that the creature
    /// itself can't be pointed away.
    /// </summary>
    /// <param name="writing">Boxes around words, in fractions of the cut-out.</param>
    public PaperCut Without(IReadOnlyList<Area> writing)
    {
        if (writing.Count == 0)
        {
            return this;
        }

        var (width, height) = (Beast.Width, Beast.Height);
        var empty = new bool[Solid.Length];

        for (var i = 0; i < empty.Length; i++)
        {
            empty[i] = Solid[i] == 0;
        }

        // Without their rims of paper, which run together where two things are close: a name is often written right under the feet
        var fromEdge = DistanceFrom(empty, width, height, RimWidth + 1);
        var drawn = new bool[Solid.Length];

        for (var i = 0; i < drawn.Length; i++)
        {
            drawn[i] = fromEdge[i] > RimWidth;
        }

        var pieces = Parts(drawn, width, height, isCornerwise: false);

        if (pieces.Count < 2)
        {
            return this;
        }

        var creature = pieces.MaxBy(p => p.Count)!;
        var onCreature = new bool[Solid.Length];

        foreach (var at in creature.Pixels)
        {
            onCreature[at] = true;
        }

        var beside = writing.Select(w => w.InPicture()).Where(w => w.Size > 0 && !Holds(w, creature) && !onCreature[Math.Min(height - 1, (int)(w.Middle.Y * height)) * width + Math.Min(width - 1, (int)(w.Middle.X * width))]).ToList();
        var loose = pieces.Where(p => p != creature && beside.Any(w => Touches(w, p))).ToList();

        if (loose.Count == 0)
        {
            return this;
        }

        var (beast, solid) = ((byte[])Beast.Rgba.Clone(), (byte[])Solid.Clone());
        var (gone, kept) = (new bool[solid.Length], new bool[solid.Length]);

        foreach (var piece in pieces)
        {
            foreach (var at in piece.Pixels)
            {
                (loose.Contains(piece) ? gone : kept)[at] = true;
            }
        }

        // Its rim of paper goes with it, as far as that isn't nearer to something that stays
        var (fromGone, fromKept) = (DistanceFrom(gone, width, height, RimWidth + 3), DistanceFrom(kept, width, height, RimWidth + 3));

        for (var i = 0; i < solid.Length; i++)
        {
            if (fromGone[i] <= RimWidth + 2 && fromGone[i] < fromKept[i])
            {
                (beast[i * 4 + 3], solid[i]) = (0, 0);
            }
        }

        return this with { Beast = new Pixels(beast, width, height), Solid = solid };

        bool Holds(Area box, Part piece) => piece.Left >= box.Left * width - 2 && piece.Right < box.Right * width + 2 && piece.Top >= box.Top * height - 2 && piece.Bottom < box.Bottom * height + 2;

        bool Touches(Area box, Part piece) => piece.Left < box.Right * width && piece.Right >= box.Left * width && piece.Top < box.Bottom * height && piece.Bottom >= box.Top * height;
    }

    /// <summary>The lines and what they enclose, also where a line was left open by a gap of at most twice <paramref name="gap"/>.</summary>
    private static bool[] Enclosed(bool[] ink, int width, int height, int gap)
    {
        var around = FromEdges(ink, width, height);

        // Whatever can't be reached from the edges without coming nearer than the gap to a line is inside, and so is the paper within the gap of it
        var fromInk = DistanceFrom(ink, width, height, gap + 1);
        var wall = new bool[ink.Length];

        for (var i = 0; i < ink.Length; i++)
        {
            wall[i] = fromInk[i] <= gap;
        }

        var reached = FromEdges(wall, width, height);
        var deep = new bool[ink.Length];

        for (var i = 0; i < ink.Length; i++)
        {
            deep[i] = !wall[i] && !reached[i];
        }

        var fromDeep = DistanceFrom(deep, width, height, gap + 2);
        var body = new bool[ink.Length];

        for (var i = 0; i < ink.Length; i++)
        {
            body[i] = ink[i] || !around[i] || fromDeep[i] <= gap + 1;
        }

        // A corner that was farther than that from the middle is inside too
        around = FromEdges(body, width, height);

        for (var i = 0; i < ink.Length; i++)
        {
            body[i] |= !around[i];
        }

        return body;
    }

    /// <summary>Whether a place has lines on at least three of its four sides.</summary>
    private static bool IsAround(bool[] ink, int width, int height, int x, int y)
    {
        var sides = 0;

        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            for (var (atX, atY) = (x + dx, y + dy); atX >= 0 && atY >= 0 && atX < width && atY < height; (atX, atY) = (atX + dx, atY + dy))
            {
                if (ink[atY * width + atX])
                {
                    sides++;
                    break;
                }
            }
        }

        return sides >= 3;
    }

    /// <summary>How much of its convex hull a shape fills, from 0 to 1.</summary>
    public static double Solidity(bool[] shape, int width, int height)
    {
        var (lefts, rights) = (new List<(int X, int Y)>(), new List<(int X, int Y)>());
        var filled = 0;

        for (var y = 0; y < height; y++)
        {
            var (first, last) = (-1, -1);

            for (var x = 0; x < width; x++)
            {
                if (shape[y * width + x])
                {
                    (first, last) = (first < 0 ? x : first, x);
                    filled++;
                }
            }

            if (first >= 0)
            {
                lefts.Add((first, y));
                rights.Add((last + 1, y));
            }
        }

        if (filled == 0)
        {
            return 0;
        }

        // The hull's left and right sides, each as a chain that only ever turns one way
        var hull = Chain(lefts, isLeftSide: true);
        hull.AddRange(Enumerable.Reverse(Chain(rights, isLeftSide: false)));
        var area = 0.0;

        for (var i = 0; i < hull.Count; i++)
        {
            var (a, b) = (hull[i], hull[(i + 1) % hull.Count]);
            area += (double)a.X * b.Y - (double)b.X * a.Y;
        }

        // Rows are one pixel tall, so the hull of their ends is one row short of the shape
        area = Math.Abs(area) / 2 + (hull.Max(p => p.X) - hull.Min(p => p.X));
        return Math.Min(1, filled / Math.Max(1, area));

        static List<(int X, int Y)> Chain(List<(int X, int Y)> points, bool isLeftSide)
        {
            var chain = new List<(int X, int Y)>();

            foreach (var point in points)
            {
                while (chain.Count >= 2)
                {
                    var (a, b) = (chain[^2], chain[^1]);
                    var cross = (long)(b.X - a.X) * (point.Y - a.Y) - (long)(b.Y - a.Y) * (point.X - a.X);

                    // Rows go down the picture, so a point left of the line from the one before to the one after has a cross product below zero
                    if (isLeftSide ? cross >= 0 : cross <= 0)
                    {
                        chain.RemoveAt(chain.Count - 1);
                    }
                    else
                    {
                        break;
                    }
                }

                chain.Add(point);
            }

            return chain;
        }
    }

    /// <summary>The value below which this share of the values lie.</summary>
    private static float Percentile(float[] values, double share)
    {
        var bins = new int[256];

        foreach (var value in values)
        {
            bins[(int)(Math.Clamp(value, 0, 1) * 255)]++;
        }

        var (seen, wanted) = (0, values.Length * share);

        for (var bin = 0; bin < bins.Length; bin++)
        {
            seen += bins[bin];

            if (seen >= wanted)
            {
                return bin / 255f;
            }
        }

        return 1;
    }

    /// <summary>The mean of the chosen pixels around each pixel. Where none is near, the value the whole photo has.</summary>
    private static float[] PaperNear(float[] values, bool[] chosen, int width, int height, int reach, float otherwise)
    {
        var (sums, weights) = (new float[values.Length], new float[values.Length]);

        for (var i = 0; i < values.Length; i++)
        {
            (sums[i], weights[i]) = chosen[i] ? (values[i], 1) : (0, 0);
        }

        sums = Blur(Blur(sums, width, height, reach), width, height, reach);
        weights = Blur(Blur(weights, width, height, reach), width, height, reach);

        for (var i = 0; i < values.Length; i++)
        {
            sums[i] = weights[i] > 0.02f ? sums[i] / weights[i] : otherwise;
        }

        return sums;
    }

    /// <summary>The value of a small picture at a place between its pixels.</summary>
    private static float Sample(float[] map, int width, int height, double x, double y)
    {
        var (fromX, fromY) = (Math.Clamp(x - 0.5, 0, width - 1), Math.Clamp(y - 0.5, 0, height - 1));
        var (x0, y0) = ((int)fromX, (int)fromY);
        var (x1, y1) = (Math.Min(x0 + 1, width - 1), Math.Min(y0 + 1, height - 1));
        var (shareX, shareY) = ((float)(fromX - x0), (float)(fromY - y0));
        var upper = map[y0 * width + x0] * (1 - shareX) + map[y0 * width + x1] * shareX;
        var lower = map[y1 * width + x0] * (1 - shareX) + map[y1 * width + x1] * shareX;
        return upper * (1 - shareY) + lower * shareY;
    }

    /// <summary>The largest connected part of what is set.</summary>
    private static bool[] Largest(bool[] set, int width, int height, out int size)
    {
        var best = Parts(set, width, height, isCornerwise: false).MaxBy(p => p.Count);
        var to = new bool[set.Length];
        size = best?.Count ?? 0;

        foreach (var at in best?.Pixels ?? [])
        {
            to[at] = true;
        }

        return to;
    }

    private sealed record Part(List<int> Pixels, int Left, int Top, int Right, int Bottom)
    {
        public int Count => Pixels.Count;
    }

    /// <summary>The connected parts of what is set. Lines that touch only at a corner are one part, as a pen draws them.</summary>
    private static List<Part> Parts(bool[] set, int width, int height, bool isCornerwise = true)
    {
        var seen = new bool[set.Length];
        var parts = new List<Part>();
        var queue = new Queue<int>();

        for (var start = 0; start < set.Length; start++)
        {
            if (seen[start] || !set[start])
            {
                continue;
            }

            var pixels = new List<int>();
            var (left, top, right, bottom) = (width, height, -1, -1);
            queue.Enqueue(start);
            seen[start] = true;

            while (queue.TryDequeue(out var at))
            {
                pixels.Add(at);
                var (x, y) = (at % width, at / width);
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));

                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var (nx, ny) = (x + dx, y + dy);

                        if ((dx == 0 && dy == 0) || (!isCornerwise && dx != 0 && dy != 0) || nx < 0 || ny < 0 || nx >= width || ny >= height)
                        {
                            continue;
                        }

                        var next = ny * width + nx;

                        if (!seen[next] && set[next])
                        {
                            seen[next] = true;
                            queue.Enqueue(next);
                        }
                    }
                }
            }

            parts.Add(new Part(pixels, left, top, right, bottom));
        }

        return parts;
    }

    /// <summary>What can be reached from the edges of the picture without crossing what is set.</summary>
    private static bool[] FromEdges(bool[] wall, int width, int height)
    {
        var reached = new bool[wall.Length];
        var queue = new Queue<int>();

        for (var x = 0; x < width; x++)
        {
            Start(x);
            Start((height - 1) * width + x);
        }

        for (var y = 0; y < height; y++)
        {
            Start(y * width);
            Start(y * width + width - 1);
        }

        while (queue.TryDequeue(out var at))
        {
            var x = at % width;
            Look(at - width, at >= width);
            Look(at + width, at + width < wall.Length);
            Look(at - 1, x > 0);
            Look(at + 1, x < width - 1);
        }

        return reached;

        void Start(int at) => Look(at, true);

        void Look(int at, bool isInside)
        {
            if (isInside && !reached[at] && !wall[at])
            {
                reached[at] = true;
                queue.Enqueue(at);
            }
        }
    }

    /// <summary>How far each pixel is from what is set, in pixels, up to a limit.</summary>
    private static float[] DistanceFrom(bool[] set, int width, int height, int limit)
    {
        const float Straight = 1, Diagonal = 1.4142f;
        var far = limit + 2f;
        var distance = new float[set.Length];

        for (var i = 0; i < set.Length; i++)
        {
            distance[i] = set[i] ? 0 : far;
        }

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var at = y * width + x;
                var best = distance[at];
                best = x > 0 ? Math.Min(best, distance[at - 1] + Straight) : best;
                best = y > 0 ? Math.Min(best, distance[at - width] + Straight) : best;
                best = x > 0 && y > 0 ? Math.Min(best, distance[at - width - 1] + Diagonal) : best;
                best = x < width - 1 && y > 0 ? Math.Min(best, distance[at - width + 1] + Diagonal) : best;
                distance[at] = best;
            }
        }

        for (var y = height - 1; y >= 0; y--)
        {
            for (var x = width - 1; x >= 0; x--)
            {
                var at = y * width + x;
                var best = distance[at];
                best = x < width - 1 ? Math.Min(best, distance[at + 1] + Straight) : best;
                best = y < height - 1 ? Math.Min(best, distance[at + width] + Straight) : best;
                best = x < width - 1 && y < height - 1 ? Math.Min(best, distance[at + width + 1] + Diagonal) : best;
                best = x > 0 && y < height - 1 ? Math.Min(best, distance[at + width - 1] + Diagonal) : best;
                distance[at] = best;
            }
        }

        return distance;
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
