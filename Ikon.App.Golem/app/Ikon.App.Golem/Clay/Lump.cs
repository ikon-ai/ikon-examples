/// <summary>One lump of clay, as the browser moulds it (frontend-node/src/lib/golem/clay.ts).</summary>
public sealed record Lump(string Name, string On, string Shape, string Color, double[] At, double[] Size, double[] Turn, double[][] Points, double R, double R2, double Soft, bool Mirror, bool Cut);

public sealed record Eyes(int Count, double Y, double Gap, double Size, string Color);

public sealed record Mouth(double Y, double Width);

public sealed record Brows(double Size, string Color);

public sealed record Face(Eyes Eyes, Mouth Mouth, Brows Brows);

/// <summary>
/// Reads the one-line form in which an AI writes a lump, such as "belly body ball #cc7755 at=0,.75,0 size=.8,.9,.7 soft=.15". A line takes far
/// fewer words than JSON would, so a figure comes quickly and each lump can be shown as soon as its line is there.
/// </summary>
public static partial class Clay
{
    /// <summary>The most lumps in one figure, both sides counted once.</summary>
    public const int Most = 60;

    private static readonly string[] Places = ["body", "head", "arm", "forearm", "leg", "tail"];
    private static readonly string[] Shapes = ["ball", "roll", "box", "drum", "ring"];

    /// <returns>The lump, or null when the line makes no sense. One bad line must not cost the whole figure.</returns>
    public static Lump? Read(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // An AI doesn't always keep the order, and it doesn't matter
        var place = words.Skip(1).FirstOrDefault(Places.Contains);
        var shape = words.Skip(1).FirstOrDefault(Shapes.Contains);
        var color = words.Select(w => w[(w.IndexOf('=') + 1)..]).FirstOrDefault(w => Color().IsMatch(w));

        if (place == null || shape == null || color == null)
        {
            return null;
        }

        var said = Said(words);
        var points = said.GetValueOrDefault("pts", "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => Three(p, 3)).Take(12).ToArray();
        var r = Numbers(said.GetValueOrDefault("r", "")) is { Length: > 0 } two ? two : [0.08];

        if (shape == "roll" ? points.Length < 2 : !said.ContainsKey("at"))
        {
            return null;
        }

        return new Lump(words[0], place, shape, color.ToLowerInvariant(), Three(said.GetValueOrDefault("at", ""), 3), Three(said.GetValueOrDefault("size", ".2,.2,.2"), 3),
            Three(said.GetValueOrDefault("turn", ""), 360), points, Math.Clamp(r[0], 0.012, 1.5), Math.Clamp(r[^1], 0.012, 1.5),
            Math.Clamp(One(said, "soft", 0.06), 0, 0.4), words.Contains("mirror"), words.Contains("cut"));
    }

    /// <summary>Reads a face, such as "eyes=2 y=1.58 gap=.26 size=.17 iris=#3a6b4f mouth=1.33 width=.3 brows=.05 browcolor=#5a3a20".</summary>
    public static Face? ReadFace(string line)
    {
        var said = Said(line.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        if (!said.ContainsKey("y") || !said.ContainsKey("mouth"))
        {
            return null;
        }

        string Shade(string key, string otherwise) => said.TryGetValue(key, out var c) && Color().IsMatch(c) ? c : otherwise;

        return new Face(
            new Eyes((int)Math.Clamp(One(said, "eyes", 2), 1, 3), Math.Clamp(One(said, "y", 1), 0, 3), Math.Clamp(One(said, "gap", 0.25), 0.05, 1.5), Math.Clamp(One(said, "size", 0.16), 0.05, 0.6), Shade("iris", "#4a3524")),
            new Mouth(Math.Clamp(One(said, "mouth", 0.8), 0, 3), Math.Clamp(One(said, "width", 0.28), 0.08, 1.2)),
            new Brows(Math.Clamp(One(said, "brows", 0), 0, 0.2), Shade("browcolor", "#4a3524")));
    }

    /// <summary>A colour for the paper behind the figure, or null when it isn't one.</summary>
    public static string? Paper(string color) => Color().IsMatch(color.Trim()) ? color.Trim() : null;

    /// <summary>Whether words on this paper have to be light.</summary>
    public static bool IsDark(string paper) =>
        Paper(paper) is { } c && int.Parse(c.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture) is var n && (((n >> 16) & 255) * 0.3) + (((n >> 8) & 255) * 0.59) + ((n & 255) * 0.11) < 140;

    /// <summary>Puts new lumps in, each in the place of the one with its name, and takes others out.</summary>
    public static IReadOnlyList<string> Change(IReadOnlyList<string> lines, IReadOnlyList<string> put, IReadOnlyList<string> remove)
    {
        static string NameOf(string line) => line.TrimStart().Split(' ')[0];
        var good = put.Where(line => Read(line) != null).ToList();
        var kept = lines.Where(line => !remove.Contains(NameOf(line))).Select(line => good.LastOrDefault(g => NameOf(g) == NameOf(line)) ?? line).ToList();
        kept.AddRange(good.Where(g => kept.All(line => NameOf(line) != NameOf(g))));
        return [.. kept.Distinct().Take(Most)];
    }

    public static IReadOnlyList<Lump> ReadAll(IEnumerable<string> lines) => [.. lines.Select(Read).OfType<Lump>().Take(Most)];

    private static Dictionary<string, string> Said(IEnumerable<string> words) =>
        words.Select(w => w.Split('=', 2)).Where(w => w.Length == 2).GroupBy(w => w[0]).ToDictionary(g => g.Key, g => g.Last()[1]);

    private static double[] Numbers(string text) =>
        [.. text.Split(',').Select(n => double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : double.NaN).Where(v => !double.IsNaN(v))];

    private static double[] Three(string text, double limit)
    {
        var n = Numbers(text);
        return [.. Enumerable.Range(0, 3).Select(i => i < n.Length ? Math.Clamp(n[i], -limit, limit) : 0)];
    }

    private static double One(Dictionary<string, string> said, string key, double otherwise) => said.TryGetValue(key, out var text) && Numbers(text) is { Length: > 0 } n ? n[0] : otherwise;

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex Color();
}
