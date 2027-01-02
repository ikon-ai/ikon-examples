/// <summary>How much a fault matters.</summary>
public enum Grade
{
    /// <summary>Someone can get hurt.</summary>
    Danger,

    /// <summary>Something is broken, missing or wrong.</summary>
    Repair,

    /// <summary>It only looks bad.</summary>
    Cosmetic,
}

/// <summary>Where on a picture something is, in thousandths of its width and height.</summary>
public sealed record Mark(int Left, int Top, int Right, int Bottom)
{
    public double X => (Left + Right) / 2.0;
    public double Y => (Top + Bottom) / 2.0;

    /// <summary>Reads what a vision model writes: top, left, bottom, right. Null when it marks nothing.</summary>
    public static Mark? Read(IReadOnlyList<int>? box)
    {
        if (box is not { Count: 4 })
        {
            return null;
        }

        var c = box.Select(v => Math.Clamp(v, 0, 1000)).ToArray();
        var mark = new Mark(Math.Min(c[1], c[3]), Math.Min(c[0], c[2]), Math.Max(c[1], c[3]), Math.Max(c[0], c[2]));
        return mark.Right - mark.Left < 2 || mark.Bottom - mark.Top < 2 ? null : mark;
    }
}

/// <summary>
/// The part of a picture that is kept for a fault: the fault with some of what is around it, in pixels of the picture. The rest of the picture
/// is never kept or shown to anybody, because it can show a person, papers or a screen that have nothing to do with the fault.
/// </summary>
/// <param name="Mark">Where the fault is in the part that is kept.</param>
public sealed record Cut(int X, int Y, int Width, int Height, Mark? Mark)
{
    /// <summary>The shape of every kept picture.</summary>
    public const double Aspect = 4.0 / 3;

    /// <summary>A close-up is at least this share of the widest cut that fits in the picture, so that people can see where in the room the fault is.</summary>
    public const double Closest = 0.42;

    /// <summary>
    /// Never more than this share of the picture's width or of its height. Without it a camera that films in the kept shape would have its whole
    /// picture kept for a fault that has no mark or a large one.
    /// </summary>
    public const double Most = 0.75;

    /// <summary>How much wider than the fault the kept part is.</summary>
    private const double Margin = 1.8;

    /// <summary>A fault without a mark keeps the middle of the picture.</summary>
    public static Cut Of(Mark? mark, int width, int height)
    {
        (width, height) = (Math.Max(1, width), Math.Max(1, height));
        var picture = (double)width / height;

        // The largest part of the picture that has the shape of the kept one, as a share of the picture
        var widest = Math.Min(1, Aspect / picture);
        var wide = widest * Most;

        if (mark != null)
        {
            var needed = Math.Max((mark.Right - mark.Left) / 1000.0, (mark.Bottom - mark.Top) / 1000.0 * Aspect / picture) * Margin;
            wide = Math.Clamp(needed, widest * Closest, widest * Most);
        }

        var high = wide * picture / Aspect;
        var w = Math.Clamp((int)Math.Round(wide * width), 1, width);
        var h = Math.Clamp((int)Math.Round(high * height), 1, height);
        var x = Math.Clamp((int)Math.Round(((mark?.X ?? 500) / 1000 - wide / 2) * width), 0, width - w);
        var y = Math.Clamp((int)Math.Round(((mark?.Y ?? 500) / 1000 - high / 2) * height), 0, height - h);
        var within = mark == null ? null : new Mark(Within(mark.Left, width, x, w), Within(mark.Top, height, y, h), Within(mark.Right, width, x, w), Within(mark.Bottom, height, y, h));
        return new Cut(x, y, w, h, within);
    }

    private static int Within(int thousandth, int size, int from, int length) => (int)Math.Clamp(Math.Round((thousandth / 1000.0 * size - from) * 1000 / length), 0, 1000);
}

/// <summary>One fault on the list.</summary>
/// <param name="Mark">Where the fault is on the picture that is kept of it.</param>
public sealed record Snag(int Number, string Place, string What, string Trade, Grade Grade, Mark? Mark, bool IsFixed = false, bool IsRemoved = false)
{
    /// <summary>Every word of the fault that people read, as one text to check.</summary>
    public string Text => $"{Place}: {What}. {Trade}";

    /// <summary>False for a fault that was taken off the list, whose picture is not saved.</summary>
    public bool KeepsPicture => !IsRemoved;
}

/// <summary>The list of one walk. It knows nothing of cameras or AI, and every change gives a new list.</summary>
public sealed record Walk(string Brief, DateTime At)
{
    public const int MostSnags = 60;
    private const int LongestText = 120;
    private const int LongestWord = 40;

    public IReadOnlyList<Snag> Snags { get; init; } = [];
    public string Summary { get; init; } = "";

    /// <summary>What is on the list now, without what was taken off.</summary>
    public IEnumerable<Snag> Listed => Snags.Where(s => !s.IsRemoved);

    public bool IsFull => Snags.Count >= MostSnags;

    /// <summary>Adds a fault under the next number. A number is never used again, because people have already said it aloud.</summary>
    public (Walk Walk, Snag? Added) Add(string place, string what, string trade, Grade grade, Mark? mark)
    {
        what = Clean(what, LongestText).TrimEnd('.');

        // The same words in the same place are the same fault, also when it was taken off the list
        if (what.Length == 0 || IsFull || Snags.Any(s => Same(s.What, what) && Same(s.Place, Clean(place, LongestWord))))
        {
            return (this, null);
        }

        var added = new Snag(Snags.Count + 1, Clean(place, LongestWord), what, Clean(trade, LongestWord), grade, mark);
        return (this with { Snags = [.. Snags, added] }, added);
    }

    /// <summary>Changes one fault. A number that isn't on the list changes nothing.</summary>
    public (Walk Walk, Snag? Changed) Change(int number, Func<Snag, Snag> change)
    {
        var old = Snags.FirstOrDefault(s => s.Number == number);

        if (old == null || change(old) is var changed && changed == old)
        {
            return (this, null);
        }

        var cleaned = change(old) with { Number = number };
        return (this with { Snags = [.. Snags.Select(s => s.Number == number ? cleaned : s)] }, cleaned);
    }

    /// <summary>The list as it is read afterwards: place by place in the order of the walk, and in each place the worst first.</summary>
    public IReadOnlyList<(string Place, IReadOnlyList<Snag> Snags)> ByPlace() =>
        [.. Listed.GroupBy(s => s.Place, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Min(s => s.Number))
            .Select(g => (g.First().Place, (IReadOnlyList<Snag>)[.. g.OrderBy(s => s.Grade).ThenBy(s => s.Number)]))];

    /// <summary>Every text of the walk that others would read, each to be checked before they do.</summary>
    public IEnumerable<string> Texts() => new[] { Brief, Summary }.Concat(Listed.Select(s => s.Text)).Where(t => t.Length > 0).Distinct();

    /// <summary>
    /// The walk as people other than its owner get it: only what a check has passed. A fault whose words did not pass, or that was taken off, is
    /// not there at all, and neither are words about the walk that did not pass.
    /// </summary>
    public Walk ForOthers(Func<string, bool> passed) => this with
    {
        Brief = passed(Brief) ? Brief : "",
        Summary = Summary.Length > 0 && passed(Summary) ? Summary : "",
        Snags = [.. Listed.Where(s => passed(s.Text))],
    };

    /// <summary>A walk's name in the log: a short hash of the room. Whoever has the room can open a shared walk, so the log never has the room itself.</summary>
    public static string Tag(string room) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(room)))[..8].ToLowerInvariant();

    /// <summary>A name for a failure in the log. An exception's message can repeat what a person said or what a model wrote, so the log gets only its kind.</summary>
    public static string Kind(Exception e) => e.InnerException is { } inner ? $"{e.GetType().Name} from {inner.GetType().Name}" : e.GetType().Name;

    public static string Clean(string? text, int longest)
    {
        var clean = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return clean.Length <= longest ? clean : clean[..longest].TrimEnd();
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
