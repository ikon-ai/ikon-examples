/// <summary>
/// Where the window is from a given moment. Centre is a fraction of the frame along the axis the window
/// slides on: 0 at the left or top edge, 1 at the right or bottom. The window glides to a key from the
/// one before it, or jumps there on that frame when the key is a cut.
/// </summary>
public sealed record CropKey(double At, double Centre, bool Cut);

/// <summary>A shape a video can be cropped to, and the size it is exported at.</summary>
public sealed record Shape(string Id, int Width, int Height)
{
    public double Ratio => (double)Width / Height;

    public static readonly IReadOnlyList<Shape> All =
    [
        new("9:16", 1080, 1920),
        new("4:5", 1080, 1350),
        new("1:1", 1080, 1080),
        new("16:9", 1920, 1080),
    ];

    public static Shape Of(string id) => All.FirstOrDefault(shape => shape.Id == id) ?? All[0];
}

/// <summary>The window in source pixels. It slides along x or y, and sits at CrossOffset on the other axis.</summary>
internal sealed record CropWindow(int Width, int Height, bool SlidesX, int CrossOffset);

/// <summary>
/// The arithmetic of the crop. <c>crop.ts</c> computes the same curve for the preview, so a
/// change to <see cref="CentreAt"/> is made in both.
/// </summary>
internal static class Crop
{
    public const double MinZoom = 0.2;

    // Two keys closer than this are one key being adjusted
    private const double MergeSeconds = 0.15;

    // A key set this close to a scene change is meant for the scene change
    private const double SnapSeconds = 0.2;

    // Slower than this, the measured drift is noise; faster, the pan is unpleasant to watch
    private const double MinDriftPerSecond = 0.012;
    private const double MaxDriftPerSecond = 0.08;
    private const double MinDriftSeconds = 1.5;

    /// <summary>The largest window of the shape that fits the frame, scaled by zoom.</summary>
    public static CropWindow WindowFor(int frameWidth, int frameHeight, Shape shape, double zoom, double cross)
    {
        double ratio = (double)frameWidth / frameHeight;
        bool slidesX = ratio > shape.Ratio || (ratio == shape.Ratio && frameWidth >= frameHeight);
        int maxWidth = slidesX ? Math.Min(frameWidth, Even(frameHeight * shape.Ratio)) : frameWidth;
        int maxHeight = slidesX ? frameHeight : Math.Min(frameHeight, Even(frameWidth / shape.Ratio));
        zoom = Math.Clamp(zoom, MinZoom, 1);
        int width = Math.Min(maxWidth, Even(maxWidth * zoom));
        int height = Math.Min(maxHeight, Even(maxHeight * zoom));
        int room = slidesX ? frameHeight - height : frameWidth - width;

        return new CropWindow(width, height, slidesX, (int)(room * Math.Clamp(cross, 0, 1)) / 2 * 2);
    }

    // The encoder takes only even sizes
    private static int Even(double value) => Math.Max(2, (int)Math.Round(value / 2) * 2);

    public static double CentreAt(IReadOnlyList<CropKey> keys, double at)
    {
        if (keys.Count == 0)
        {
            return 0.5;
        }

        if (at <= keys[0].At)
        {
            return keys[0].Centre;
        }

        for (int i = 1; i < keys.Count; i++)
        {
            if (at < keys[i].At)
            {
                if (keys[i].Cut)
                {
                    return keys[i - 1].Centre;
                }

                var (a, b, c, d) = Glide(keys, i);
                double u = (at - keys[i - 1].At) / (keys[i].At - keys[i - 1].At);
                return a + u * (b + u * (c + u * d));
            }
        }

        return keys[^1].Centre;
    }

    /// <summary>
    /// The window's leading edge in source pixels as an ffmpeg expression of t, the same curve as
    /// <see cref="CentreAt"/>. ffmpeg's expressions have no loops, so the keys become nested conditions.
    /// </summary>
    public static string OffsetExpression(IReadOnlyList<CropKey> keys, int frameSize, int windowSize)
    {
        int reach = frameSize - windowSize;

        if (reach <= 0)
        {
            return "0";
        }

        string centre = Number(keys.Count == 0 ? 0.5 : keys[^1].Centre);

        for (int i = keys.Count - 1; i >= 1; i--)
        {
            string between = Number(keys[i - 1].Centre);

            if (!keys[i].Cut)
            {
                var (a, b, c, d) = Glide(keys, i);
                string u = $"((t-{Number(keys[i - 1].At)})/{Number(keys[i].At - keys[i - 1].At)})";
                between = $"({Number(a)}+{u}*({Number(b)}+{u}*({Number(c)}+{u}*{Number(d)})))";
            }

            centre = $"if(lt(t,{Number(keys[i].At)}),{between},{centre})";
        }

        if (keys.Count > 0)
        {
            centre = $"if(lt(t,{Number(keys[0].At)}),{Number(keys[0].Centre)},{centre})";
        }

        return $"min(max({centre}*{frameSize}-{Number(windowSize / 2.0)},0),{reach})";
    }

    private static string Number(double value) => value.ToString("0.#####", CultureInfo.InvariantCulture);

    /// <summary>The cubic from key index - 1 to key index, as a + u(b + u(c + ud)) for u from 0 to 1.</summary>
    private static (double A, double B, double C, double D) Glide(IReadOnlyList<CropKey> keys, int index)
    {
        var from = keys[index - 1];
        var to = keys[index];
        double span = to.At - from.At;
        double leaving = Slope(keys, index - 1) * span;
        double arriving = Slope(keys, index) * span;
        double distance = to.Centre - from.Centre;

        return (from.Centre, leaving, 3 * distance - 2 * leaving - arriving, arriving + leaving - 2 * distance);
    }

    // The slope of the line between a key's neighbours. A cut separates neighbours.
    private static double Slope(IReadOnlyList<CropKey> keys, int index)
    {
        var before = index > 0 && !keys[index].Cut ? keys[index - 1] : keys[index];
        var after = index + 1 < keys.Count && !keys[index + 1].Cut ? keys[index + 1] : keys[index];
        double span = after.At - before.At;
        return span > 0 ? (after.Centre - before.Centre) / span : 0;
    }

    /// <summary>The keys after the window is moved to a place at a given moment.</summary>
    public static IReadOnlyList<CropKey> WithKey(IReadOnlyList<CropKey> keys, IReadOnlyList<double> cuts, double at, double centre)
    {
        double nearestCut = cuts.DefaultIfEmpty(double.NegativeInfinity).MinBy(cut => Math.Abs(cut - at));
        bool onCut = Math.Abs(nearestCut - at) < SnapSeconds;
        double moment = onCut ? nearestCut : at;
        var near = keys.Where(key => Math.Abs(key.At - moment) < MergeSeconds).ToList();
        bool cut = onCut || near.Any(key => key.Cut);

        if (!onCut && near.Count > 0)
        {
            moment = near[0].At;
        }

        return keys.Except(near).Append(new CropKey(moment, Math.Clamp(centre, 0, 1), cut)).OrderBy(key => key.At).ToList();
    }

    /// <summary>The scenes between the cuts. A scene shorter than half a second joins the one before it.</summary>
    public static List<(double From, double To)> Scenes(IReadOnlyList<double> cuts, double duration)
    {
        var scenes = new List<(double From, double To)>();
        double from = 0;

        foreach (double to in cuts.Where(cut => cut > 0 && cut < duration).Append(duration))
        {
            if (to - from < 0.5 && scenes.Count > 0)
            {
                scenes[^1] = (scenes[^1].From, to);
            }
            else
            {
                scenes.Add((from, to));
            }

            from = to;
        }

        return scenes;
    }

    /// <summary>
    /// The moments whose frames show where the subject is. Three frames show whether the subject moves in a
    /// scene, and a short scene needs one. When that comes to more frames than <paramref name="most"/>, each scene
    /// gets one. When there are more scenes than frames, only the longest scenes get one, because a wrong crop
    /// is seen longest there.
    /// </summary>
    public static List<(int Scene, double At)> Moments(IReadOnlyList<(double From, double To)> scenes, int most)
    {
        var numbered = scenes.Select((scene, index) => (Index: index, scene.From, Length: scene.To - scene.From)).ToList();
        var full = numbered.SelectMany(scene => (scene.Length >= 2 ? new[] { 0.15, 0.5, 0.85 } : [0.5])
            .Select(share => (Scene: scene.Index, At: scene.From + scene.Length * share))).ToList();

        if (full.Count <= most)
        {
            return full;
        }

        return numbered.OrderByDescending(scene => scene.Length).Take(most).OrderBy(scene => scene.Index)
            .Select(scene => (Scene: scene.Index, At: scene.From + scene.Length * 0.5)).ToList();
    }

    /// <summary>
    /// Keys from where the subject was seen in each scene. The window holds still when the subject does,
    /// or moves at one steady speed through the scene, and jumps where the scene changes.
    /// </summary>
    public static IReadOnlyList<CropKey> FitKeys(
        IReadOnlyList<(double From, double To)> scenes, IReadOnlyList<(int Scene, double At, double Centre)> sightings)
    {
        var keys = new List<CropKey>();

        for (int i = 0; i < scenes.Count; i++)
        {
            var (from, to) = scenes[i];
            var seen = sightings.Where(sighting => sighting.Scene == i).ToList();

            if (seen.Count == 0)
            {
                continue;
            }

            double meanAt = seen.Average(s => s.At);
            double meanCentre = seen.Average(s => s.Centre);
            double variance = seen.Sum(s => (s.At - meanAt) * (s.At - meanAt));
            double speed = variance > 0 && to - from >= MinDriftSeconds
                ? seen.Sum(s => (s.At - meanAt) * (s.Centre - meanCentre)) / variance
                : 0;

            if (Math.Abs(speed) < MinDriftPerSecond)
            {
                keys.Add(new CropKey(from, Math.Clamp(meanCentre, 0, 1), Cut: true));
                continue;
            }

            speed = Math.Clamp(speed, -MaxDriftPerSecond, MaxDriftPerSecond);
            double end = to - SnapSeconds;
            keys.Add(new CropKey(from, Math.Clamp(meanCentre + speed * (from - meanAt), 0, 1), Cut: true));
            keys.Add(new CropKey(end, Math.Clamp(meanCentre + speed * (end - meanAt), 0, 1), Cut: false));
        }

        return keys;
    }
}
