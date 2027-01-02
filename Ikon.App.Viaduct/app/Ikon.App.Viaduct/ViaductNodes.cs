/// <summary>What the browser sends while a bend is dragged and when it is let go.</summary>
public sealed class BendData
{
    [JsonPropertyName("bends")]
    public List<double[]> Bends { get; set; } = [];

    [JsonPropertyName("done")]
    public bool Done { get; set; }
}

public sealed class ChooseData
{
    [JsonPropertyName("index")]
    public int Index { get; set; }
}

/// <summary>The picture, drawn in the browser by frontend-node/src/lib/viaduct. The browser loads the city itself from public/site.</summary>
public static class ViaductNodes
{
    // A new bend needs a straight long enough to be worth breaking
    private const double StraightForNewBend = 260;

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <param name="look">"x,y,n" flies there; another n flies there again.</param>
    public static void ViaductView(
        this UIView view,
        string line,
        bool editable,
        bool riding,
        int? chosen,
        string? look,
        Func<BendData, Task> onBend,
        Func<int, Task> onChoose,
        string[]? style = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int lineNumber = 0) =>
        view.AddNode(
            "viaduct-view",
            new Dictionary<string, object?>
            {
                ["line"] = line,
                ["editable"] = editable,
                ["riding"] = riding,
                ["chosen"] = chosen,
                ["look"] = look,
                ["bendId"] = view.CreateAction<BendData>(args => onBend(args.Value)),
                ["chooseId"] = view.CreateAction<ChooseData>(args => onChoose(args.Value.Index)),
            },
            style: style,
            file: file,
            line: lineNumber);

    /// <summary>The viaduct as the picture needs it (LineData in line.ts).</summary>
    public static string ToPicture(Viaduct v)
    {
        double[] On(double ch)
        {
            var p = v.Track.At(ch);
            return [R(p.X), R(p.Y), R(v.Rails[(int)Math.Round(ch / v.Track.Length * (v.Rails.Count - 1))])];
        }

        return JsonSerializer.Serialize(new
        {
            rails = v.Rails.Select((z, i) => v.Track.At(v.Track.Length * i / (v.Rails.Count - 1)) is var p ? new[] { R(p.X), R(p.Y), R(z), R(p.Ch) } : []),
            spans = v.Spans.Select(s => new { from = R(s.From), to = R(s.To), depth = R(s.Girder.Depth(s.To - s.From)), cable = s.Girder.Name == "cable" }),
            piers = v.Piers.Select(p => new { x = R(p.X), y = R(p.Y), ground = R(p.Ground), top = R(p.Top), p.Tower, p.Bad }),
            stations = v.Stations.Select(s => new { s.Name, x = R(s.X), y = R(s.Y), z = R(s.Z), s.Heading }),
            bends = v.Track.Curves.Select((ch, i) => On(ch) is var p ? new { x = p[0], y = p[1], z = p[2], at = new[] { v.Plan.Bends[i].X, v.Plan.Bends[i].Y } } : null),
            adds = v.Plan.Bends.Count >= Plan.MostBends ? [] : v.Track.Straights.Select((s, index) => (s.From, s.To, index)).Where(s => s.To - s.From > StraightForNewBend)
                .Select(s => On((s.From + s.To) / 2) is var p ? new { x = p[0], y = p[1], z = p[2], s.index } : null),
            problems = v.Problems.Where(p => p.At != null).Select(p => new { x = R(p.At!.Value.X), y = R(p.At!.Value.Y) }),
            v.InTheWay,
            flood = v.Plan.WhatIfs.Contains(WhatIf.Sea),
        }, Json);
    }

    private static double R(double value) => Math.Round(value, 1);
}
