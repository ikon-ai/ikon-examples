/// <summary>What a track may be, so that everybody can race on every one of them. An AI designs new tracks, and nothing it says is used before it has passed here.</summary>
public static partial class TrackRules
{
    public const int LongestName = 26;
    private const int MostThings = 8;
    private const int MostParts = 10;

    // Metres around the map, measured straight from point to point
    private const double Shortest = 900;
    private const double Longest = 1450;

    private const double Steepest = 0.085;

    /// <summary>Nothing may hang lower than this over the road.</summary>
    private const double Clearance = 7;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    /// <summary>The track as the browser, the cars and the database read it.</summary>
    public static string ToJson(Track track) => JsonSerializer.Serialize(track, Json);

    public static Track FromJson(string json) => JsonSerializer.Deserialize<Track>(json, Json) ?? throw new JsonException("The track is empty");

    /// <summary>Brings every number and colour of a design within the limits.</summary>
    public static Track Check(Track design) => design with
    {
        Name = CleanName(design.Name),
        Points = CheckPoints(design.Points),
        Road = design.Road with
        {
            // Skid marks and lines have to be seen on it
            Color = Between(Color(design.Road.Color, "#3A3D45"), 0.012, 0.45),
            Lines = Color(design.Road.Lines, "#F5F1E8"),
            Kerb = Color(design.Road.Kerb, "#E8402A"),
            Kerb2 = Color(design.Road.Kerb2, "#F7F4EC"),
            Wet = Within(design.Road.Wet, 0, 1),
        },
        Ground = design.Ground with
        {
            Color = Color(design.Ground.Color, "#7FA650"),
            Color2 = Color(design.Ground.Color2, "#9DBB62"),
            Hills = Within(design.Ground.Hills, 0, 1),
        },
        Walls = new Walls(Color(design.Walls.Color, "#F2EFE6"), Color(design.Walls.Stripe, "#E8402A"), Within(design.Walls.Glow, 0, 1)),
        Sky = design.Sky with
        {
            Top = Color(design.Sky.Top, "#3E7FC8"),
            Horizon = Color(design.Sky.Horizon, "#FFD9AE"),
            Sun = Color(design.Sky.Sun, "#FFE0B0"),
            Shade = Color(design.Sky.Shade, "#6A7FB8"),
            SunHeight = Within(design.Sky.SunHeight, 7, 60),
            SunSide = Within(design.Sky.SunSide, -180, 180),
            Light = Within(design.Sky.Light, 0.25, 1),
            Haze = Within(design.Sky.Haze, 0, 1),
            Clouds = Within(design.Sky.Clouds, 0, 1),
            Stars = Within(design.Sky.Stars, 0, 1),
        },
        Weather = design.Weather with { Amount = Within(design.Weather.Amount, 0, 1) },
        Lamps = new Lamps(Color(design.Lamps.Color, "#FFD08A"), Within(design.Lamps.Amount, 0, 1)),
        Things = [.. design.Things.Take(MostThings).Select(CheckThing).Where(t => t.Parts.Count > 0)],
    };

    /// <summary>A rounder, flatter and larger version of a track that can't be driven as it is.</summary>
    public static Track Tame(Track track)
    {
        var points = track.Points;
        RoadPoint At(int i) => points[(i + points.Count) % points.Count];
        List<RoadPoint> round = [.. points.Select((p, i) => p with
        {
            X = p.X * 0.6 + (At(i - 1).X + At(i + 1).X) * 0.2,
            Z = p.Z * 0.6 + (At(i - 1).Z + At(i + 1).Z) * 0.2,
            Y = p.Y * 0.8,
        })];
        // Rounding makes it smaller, and a small track has tight corners
        var scale = Around(points) / Around(round) * 1.1;
        return Check(track with { Points = [.. round.Select(p => p with { X = p.X * scale, Z = p.Z * scale })] });
    }

    /// <summary>A loop through the same points in the order they lie around their middle. It never crosses itself.</summary>
    public static Track Untangle(Track track)
    {
        var (x, z) = (track.Points.Average(p => p.X), track.Points.Average(p => p.Z));
        return Check(track with { Points = [.. track.Points.OrderBy(p => Math.Atan2(p.X - x, p.Z - z))] });
    }

    private static List<RoadPoint> CheckPoints(IReadOnlyList<RoadPoint> design)
    {
        var points = design.Where(p => double.IsFinite(p.X) && double.IsFinite(p.Z)).Take(22).ToList();

        // Two points in one place have no direction between them
        for (var i = points.Count - 1; i > 0; i--)
        {
            if (Distance(points[i], points[i - 1]) < 1)
            {
                points.RemoveAt(i);
            }
        }

        // The road is a loop, so the last point leads to the first. A design that ends where it began has one point too many
        if (points.Count > 1 && Distance(points[^1], points[0]) < 1)
        {
            points.RemoveAt(points.Count - 1);
        }

        if (points.Count < 6)
        {
            points = [.. Enumerable.Range(0, 10).Select(i => new RoadPoint(Math.Sin(i * Math.PI / 5) * 190, Math.Cos(i * Math.PI / 5) * 120, 0, 13))];
        }

        var around = Around(points);
        var scale = Math.Clamp(around, Shortest, Longest) / around;
        var (x, z) = (points.Average(p => p.X), points.Average(p => p.Z));
        points = [.. points.Select(p => new RoadPoint((p.X - x) * scale, (p.Z - z) * scale, Within(p.Y, 0, 18), Within(p.W, 11, 18)))];

        // Lowers what is too steep to reach from the points beside it. Twice around, because the last leads to the first
        for (var k = 0; k < points.Count * 2; k++)
        {
            var (a, b) = (k % points.Count, (k + 1) % points.Count);
            var most = Distance(points[a], points[b]) * Steepest;
            points[b] = points[b] with { Y = Math.Min(points[b].Y, points[a].Y + most) };
        }

        for (var k = points.Count * 2; k > 0; k--)
        {
            var (a, b) = (k % points.Count, (k - 1) % points.Count);
            var most = Distance(points[a], points[b]) * Steepest;
            points[b] = points[b] with { Y = Math.Min(points[b].Y, points[a].Y + most) };
        }

        return points;
    }

    private static double Around(IReadOnlyList<RoadPoint> points) => points.Select((p, i) => Distance(p, points[(i + 1) % points.Count])).Sum();

    private static double Distance(RoadPoint a, RoadPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    private static Thing CheckThing(Thing thing)
    {
        // How far from its middle a thing may reach, so that it stays off the road and doesn't hide the race
        var (reach, tallest, most) = thing.Place switch
        {
            Place.Beside => (7.0, 16.0, 60),
            Place.Around => (26.0, 48.0, 60),
            Place.Far => (170.0, 260.0, 16),
            _ => (24.0, 26.0, 5),
        };
        var parts = thing.Parts.Where(p => double.IsFinite(p.X + p.Y + p.Z + p.W + p.H + p.D)).Take(MostParts).ToList();

        if (parts.Count == 0)
        {
            return thing with { Parts = [] };
        }

        var wide = parts.Max(p => Math.Max(Math.Abs(p.X) + Math.Abs(p.W) / 2, Math.Abs(p.Z) + Math.Abs(p.D) / 2));
        var high = parts.Max(p => p.Y + Math.Abs(p.H));
        var scale = Math.Min(1, Math.Min(reach / Math.Max(wide, 0.1), tallest / Math.Max(high, 0.1)));
        return thing with
        {
            Name = CleanName(thing.Name),
            Count = Math.Clamp(thing.Count, 1, most),
            Vary = Within(thing.Vary, 0, 1),
            Parts = [.. parts.Select(p => CheckPart(p, scale, thing.Place))],
        };
    }

    private static Part CheckPart(Part part, double scale, Place place)
    {
        double Size(double value) => Math.Max(0.1, Math.Abs(value) * scale);
        var checkedPart = part with
        {
            X = part.X * scale,
            Y = Math.Max(0, part.Y * scale),
            Z = part.Z * scale,
            W = Size(part.W),
            H = Size(part.H),
            D = Size(part.D),
            Tilt = Within(part.Tilt, -90, 90),
            Color = Color(part.Color, "#D8D2C4"),
            Glow = Within(part.Glow, 0, 1),
            Shine = Within(part.Shine, 0, 1),
        };

        // Over the road, whatever isn't clearly beside it hangs high. A leaning part would reach down again
        if (place == Place.Over && Math.Abs(checkedPart.X) - checkedPart.W / 2 < 13)
        {
            checkedPart = checkedPart with { Y = Math.Max(checkedPart.Y, Clearance), Tilt = 0 };
        }

        return checkedPart;
    }

    public static string CleanName(string? name)
    {
        var plain = Spaces().Replace(new string([.. (name ?? "").Select(c => char.IsControl(c) ? ' ' : c)]), " ").Trim();
        return plain.Length == 0 ? "New track" : plain.Length > LongestName ? plain[..LongestName].TrimEnd() : plain;
    }

    private static double Within(double value, double low, double high) => double.IsFinite(value) ? Math.Clamp(value, low, high) : (low + high) / 2;

    private static string Color(string? value, string otherwise) => value != null && Hex().IsMatch(value) ? value.ToUpperInvariant() : otherwise;

    /// <summary>A colour made lighter or darker until its brightness is within the limits.</summary>
    private static string Between(string color, double darkest, double lightest)
    {
        for (var k = 0; k < 40 && Brightness(color) < darkest; k++)
        {
            color = Mix(color, 255);
        }

        for (var k = 0; k < 40 && Brightness(color) > lightest; k++)
        {
            color = Mix(color, 0);
        }

        return color;
    }

    private static string Mix(string color, int to) =>
        "#" + string.Concat(new[] { 1, 3, 5 }.Select(at => ((int)Math.Round(Channel(color, at) * 0.92 + to * 0.08)).ToString("X2", CultureInfo.InvariantCulture)));

    private static int Channel(string color, int at) => Convert.ToInt32(color.Substring(at, 2), 16);

    private static double Brightness(string color)
    {
        double Part(int at) => Math.Pow(Channel(color, at) / 255.0, 2.2);
        return 0.2126 * Part(1) + 0.7152 * Part(3) + 0.0722 * Part(5);
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex Hex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
