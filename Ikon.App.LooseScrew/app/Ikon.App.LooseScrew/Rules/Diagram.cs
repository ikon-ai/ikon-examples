/// <summary>What the hand does in a step. The page draws each of these in orange around the part, most of them as an arrow.</summary>
public enum Act
{
    /// <summary>Anything the page has no arrow for. The part is drawn with a plain marker.</summary>
    Do,
    Turn,
    Tighten,
    Loosen,
    Lift,
    Lower,
    Pull,
    Push,
    Slide,
    Remove,
    Fit,
    Squeeze,
    Wipe,
    Look,
    Wait,
    Tap,
}

/// <summary>The part a step is about, from the few the page can draw.</summary>
public enum Part
{
    /// <summary>Anything else: drawn as a plain block.</summary>
    Thing,
    Screw,
    Nut,
    Bolt,
    Handle,
    Valve,
    Lever,
    Hinge,
    Wheel,
    Cable,
    Door,
    Leg,
    Pipe,
    Washer,
    Pad,
}

/// <summary>Which way a part moves, as the person sees it.</summary>
public enum Way
{
    None,
    Clockwise,
    Anticlockwise,
    Up,
    Down,
    Left,
    Right,
    In,
    Out,
}

/// <summary>What is held in the hand.</summary>
public enum Tool
{
    Hand,
    Screwdriver,
    Spanner,
    AllenKey,
    Pliers,
    Cloth,
    Hammer,
}

/// <summary>A step as a small description that the page draws from: no model draws anything.</summary>
/// <param name="Count">How many of the part, from 1 to 4.</param>
public sealed record Diagram(Act Act, Part Part, Way Way, int Count, Tool Tool)
{
    public const int MostParts = 4;

    /// <summary>A diagram from a model's words. A word that is not known becomes the plain one of its kind, so every step can be drawn.</summary>
    public static Diagram From(string? act, string? part, string? way, int count, string? tool)
    {
        var doing = Read<Act>(act);
        var going = Read<Way>(way);

        // Tightening is clockwise and loosening is anticlockwise, whatever a model says
        going = doing switch { Act.Tighten => Way.Clockwise, Act.Loosen => Way.Anticlockwise, Act.Turn when going is not (Way.Clockwise or Way.Anticlockwise) => Way.Clockwise, _ => going };
        return new Diagram(doing, Read<Part>(part), going, Math.Clamp(count, 1, MostParts), Read<Tool>(tool));
    }

    private static T Read<T>(string? word) where T : struct, Enum
    {
        var key = string.Concat((word ?? "").Where(char.IsLetter));
        return Enum.GetValues<T>().FirstOrDefault(v => string.Equals(v.ToString(), key, StringComparison.OrdinalIgnoreCase));
    }
}
