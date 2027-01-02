/// <summary>How colour lies in the glass.</summary>
public enum Pattern
{
    Plain,
    Spots,
    Stripes,
    Swirl,
    Speckle,
    Fade,
    Bands,
}

/// <summary>What the surface of the glass is like.</summary>
public enum Surface
{
    Clear,
    Frosted,
    Pearly,
    Milky,
}

/// <summary>The small glass parts that can be set on a lump. Each is drawn by the browser in the app's own shapes.</summary>
public enum DetailKind
{
    Knob,
    Handle,
    Spout,
    Foot,
    Eye,
    Leaf,
    Ring,
    Bead,
}

/// <summary>Where on the lump something goes, as the person looking at it sees it.</summary>
public enum Side
{
    Top,
    Bottom,
    Left,
    Right,
    Front,
    Back,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
    FrontTop,
    FrontLeft,
    FrontRight,
}

/// <summary>A small part, sitting on one grain of the lump, so that it stays where it is when the lump is shaped on.</summary>
public sealed record Detail(DetailKind Kind, int Grain, string Color, double Size);

/// <summary>What an AI asks for. `FinishRules.Place` finds the grain.</summary>
public sealed record DetailWish(DetailKind Kind, Side Where, string Color, double Size);

/// <summary>
/// Colour, surface, name and small parts of a lump. It says nothing about where the glass is: that is only ever the work of hands.
/// </summary>
public sealed record Finish(string Name, string Color, string Second, Pattern Pattern, double Scale, Surface Surface, IReadOnlyList<Detail> Details)
{
    /// <summary>Glass straight from the furnace, with no colour of its own yet.</summary>
    public static Finish Raw { get; } = new("", FinishRules.Ember, "#FFD166", Pattern.Plain, 0.5, Surface.Clear, []);
}

public static class FinishRules
{
    public const string Ember = "#FF8A3C";
    public const int MostDetails = 6;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>Brings everything within what the browser can draw. The name is checked for wording elsewhere.</summary>
    public static Finish Check(Finish finish, int grains) => new(
        Words.CleanName(finish.Name) ?? "",
        Hex(finish.Color, Ember),
        Hex(finish.Second, "#FFFFFF"),
        Enum.IsDefined(finish.Pattern) ? finish.Pattern : Pattern.Plain,
        double.IsFinite(finish.Scale) ? Math.Clamp(finish.Scale, 0, 1) : 0.5,
        Enum.IsDefined(finish.Surface) ? finish.Surface : Surface.Clear,
        [
            .. (finish.Details ?? [])
                .Where(d => d != null && Enum.IsDefined(d.Kind) && d.Grain >= 0 && d.Grain < grains)
                .DistinctBy(d => d.Grain)
                .Take(MostDetails)
                .Select(d => d with { Color = Hex(d.Color, "#FFFFFF"), Size = double.IsFinite(d.Size) ? Math.Clamp(d.Size, 0.3, 1) : 0.6 }),
        ]);

    /// <summary>Finds for each part that is wished for the grain that sticks out farthest on its side. No two parts share a grain.</summary>
    public static IReadOnlyList<Detail> Place(Shape shape, IEnumerable<DetailWish>? wishes)
    {
        var placed = new List<Detail>();

        var sides = new List<Side>();

        foreach (var wish in (wishes ?? []).Where(w => w != null && Enum.IsDefined(w.Kind) && Enum.IsDefined(w.Where)).Take(MostDetails))
        {
            var (x, y, z) = Way(wish.Where);
            var taken = placed.Select(d => d.Grain).ToHashSet();
            // The second of a pair of eyes or feet on one side sits beside the first, not on top of it and not at the other end
            var first = wish.Kind is DetailKind.Eye or DetailKind.Foot ? Enumerable.Range(0, placed.Count).LastOrDefault(i => placed[i].Kind == wish.Kind && sides[i] == wish.Where, -1) : -1;
            var isSecond = first >= 0 && Enumerable.Range(0, placed.Count).Count(i => placed[i].Kind == wish.Kind && sides[i] == wish.Where) % 2 == 1;
            var grain = isSecond ? shape.Beside(placed[first].Grain, x, y, z, taken) : shape.Outermost(x, y, z, taken);
            placed.Add(new Detail(wish.Kind, grain, wish.Color, wish.Size));
            sides.Add(wish.Where);
        }

        return placed;
    }

    public static (double X, double Y, double Z) Way(Side side) => side switch
    {
        Side.Top => (0, 1, 0),
        Side.Bottom => (0, -1, 0),
        Side.Left => (-1, 0, 0),
        Side.Right => (1, 0, 0),
        Side.Front => (0, 0, 1),
        Side.Back => (0, 0, -1),
        Side.TopLeft => (-0.7, 0.7, 0),
        Side.TopRight => (0.7, 0.7, 0),
        Side.BottomLeft => (-0.7, -0.7, 0),
        Side.BottomRight => (0.7, -0.7, 0),
        Side.FrontTop => (0, 0.6, 0.8),
        Side.FrontLeft => (-0.6, 0, 0.8),
        _ => (0.6, 0, 0.8),
    };

    /// <returns>The colour as #RRGGBB, or the other one when it is not a colour.</returns>
    public static string Hex(string? color, string otherwise) =>
        color != null && Regex.IsMatch(color.Trim(), "^#[0-9a-fA-F]{6}$") ? color.Trim().ToUpperInvariant() : otherwise;

    public static string ToJson(Finish finish) => JsonSerializer.Serialize(finish, Json);

    /// <returns>Raw glass when the text is not a finish.</returns>
    public static Finish FromJson(string? json, int grains)
    {
        try
        {
            return json is { Length: > 0 } && JsonSerializer.Deserialize<Finish>(json, Json) is { } finish ? Check(finish, grains) : Finish.Raw;
        }
        catch (JsonException)
        {
            return Finish.Raw;
        }
    }
}
