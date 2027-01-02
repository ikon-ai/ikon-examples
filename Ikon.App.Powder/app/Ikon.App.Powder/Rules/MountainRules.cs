/// <summary>What a mountain may be, so that everybody can get down every one of them. An AI designs new mountains, and nothing it says is used before it has passed here.</summary>
public static partial class MountainRules
{
    public const int LongestName = 28;
    private const int MostGates = 22;
    private const int MostJumps = 7;

    // Metres kept free of gates before the ramp of a jump and where riders land
    private const double BeforeJump = 45;
    private const double AfterJump = 85;

    // How far to the side the next gate may be for every metre down
    private const double SteepestLine = 0.34;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    /// <summary>The mountain as the browser, the ride and the database read it.</summary>
    public static string ToJson(Mountain mountain) => JsonSerializer.Serialize(mountain, Json);

    public static Mountain FromJson(string json) => JsonSerializer.Deserialize<Mountain>(json, Json) ?? throw new JsonException("The mountain is empty");

    /// <summary>Brings every number and colour of a design within the limits.</summary>
    public static Mountain Check(Mountain design)
    {
        var length = Math.Clamp(design.Length, 900, 1800);
        var shape = CheckShape(design.Shape);
        var jumps = CheckJumps(design.Jumps, length);

        return design with
        {
            Name = CleanName(design.Name),
            Length = length,
            Bumps = Within(design.Bumps, 0, 1),
            Shape = shape,
            Jumps = jumps,
            Gates = CheckGates(design.Gates, jumps, shape, length),
            Trees = design.Trees with
            {
                Color = Color(design.Trees.Color, "#2F5D50"),
                Amount = Within(design.Trees.Amount, 0, 1),
                OnSlope = Within(design.Trees.OnSlope, 0, 0.7),
            },
            Look = CheckLook(design.Look),
            Weather = design.Weather with { Amount = Within(design.Weather.Amount, 0, 1), Wind = Within(design.Weather.Wind, -1, 1) },
        };
    }

    /// <summary>A tamer version of a mountain that turned out too hard: straighter gates, smaller jumps and fewer trees on the run.</summary>
    public static Mountain Tame(Mountain mountain) => Check(mountain with
    {
        Bumps = mountain.Bumps * 0.6,
        Shape = [.. mountain.Shape.Select(b => b with { Turn = b.Turn * 0.6, Width = b.Width + 4 })],
        Gates = [.. mountain.Gates.Select(g => g with { Side = g.Side * 0.6 })],
        Jumps = [.. mountain.Jumps.Select(j => j with { Side = j.Side * 0.4, Size = j.Size * 0.7 })],
        Trees = mountain.Trees with { OnSlope = mountain.Trees.OnSlope * 0.5 },
    });

    private static List<Bend> CheckShape(IReadOnlyList<Bend> shape)
    {
        var bends = new List<Bend>();

        foreach (var bend in shape.Take(9))
        {
            var before = bends.Count == 0 ? 0 : bends[^1].Turn;
            bends.Add(new Bend(Within(bend.Pitch, 13, 29), Within(bend.Width, 24, 46), Within(Within(bend.Turn, -22, 22), before - 26, before + 26)));
        }

        while (bends.Count < 4)
        {
            bends.Add(new Bend(19, 34, 0));
        }

        return bends;
    }

    private static List<Jump> CheckJumps(IReadOnlyList<Jump> jumps, int length)
    {
        var kept = new List<Jump>();

        foreach (var jump in jumps.Where(j => double.IsFinite(j.At)).OrderBy(j => j.At))
        {
            var s = Math.Clamp(jump.At, 0, 1) * length;
            var isApart = kept.Count == 0 || s - kept[^1].At * length >= 150;

            if (s >= 130 && s <= length - 130 && isApart && kept.Count < MostJumps)
            {
                kept.Add(new Jump(jump.At, Within(jump.Side, -0.7, 0.7), Within(jump.Size, 0, 1)));
            }
        }

        return kept;
    }

    private static List<Gate> CheckGates(IReadOnlyList<Gate> gates, List<Jump> jumps, List<Bend> shape, int length)
    {
        var narrowest = shape.Min(b => b.Width) / 2 - 5;
        var kept = new List<Gate>();
        var (s, side) = (0.0, 0.0);

        foreach (var gate in gates.Where(g => double.IsFinite(g.At)).OrderBy(g => g.At))
        {
            var at = Math.Clamp(gate.At, 0, 1) * length;

            if (kept.Count == MostGates || at < 60 || at > length - 35 || at - s < 40 || jumps.Any(j => at > j.At * length - BeforeJump && at < j.At * length + AfterJump))
            {
                continue;
            }

            // The jump in between also has to be reached, and its side counts as the last one
            var last = jumps.LastOrDefault(j => j.At * length < at);

            if (last != null && last.At * length > s)
            {
                (s, side) = (last.At * length + 34, last.Side);
            }

            var most = SteepestLine * (at - s) / narrowest;
            side = Within(Within(gate.Side, -1, 1), side - most, side + most);
            s = at;
            kept.Add(new Gate(gate.At, side));
        }

        return kept;
    }

    private static Look CheckLook(Look look)
    {
        var snow = Color(look.Snow, "#F4F6FF");

        return look with
        {
            SunHeight = Within(look.SunHeight, 5, 55),
            SunSide = Within(look.SunSide, -75, 75),
            Sun = Color(look.Sun, "#FFD2A0"),
            Light = Within(look.Light, 0.3, 1),
            Sky = Color(look.Sky, "#5B7FC4"),
            Horizon = Color(look.Horizon, "#FFC9A3"),
            Shade = Color(look.Shade, "#6F86C9"),
            // Tracks and riders can't be seen on snow that is nearly black
            Snow = Brightness(snow) < 0.1 ? "#6B6470" : snow,
            Accent = Color(look.Accent, "#E8215B"),
            Glow = Color(look.Glow, "#FF6A2A"),
            GlowAmount = Within(look.GlowAmount, 0, 1),
            Haze = Within(look.Haze, 0, 1),
            Clouds = Within(look.Clouds, 0, 1),
            Stars = Within(look.Stars, 0, 1),
            Aurora = Within(look.Aurora, 0, 1),
        };
    }

    public static string CleanName(string? name)
    {
        var plain = Spaces().Replace(new string([.. (name ?? "").Select(c => char.IsControl(c) ? ' ' : c)]), " ").Trim();
        return plain.Length == 0 ? "New mountain" : plain.Length > LongestName ? plain[..LongestName].TrimEnd() : plain;
    }

    private static double Within(double value, double low, double high) => double.IsFinite(value) ? Math.Clamp(value, low, high) : (low + high) / 2;

    private static string Color(string? value, string otherwise) => value != null && Hex().IsMatch(value) ? value.ToUpperInvariant() : otherwise;

    private static double Brightness(string color)
    {
        double Part(int at) => Math.Pow(Convert.ToInt32(color.Substring(at, 2), 16) / 255.0, 2.2);
        return 0.2126 * Part(1) + 0.7152 * Part(3) + 0.0722 * Part(5);
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex Hex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
