/// <summary>A track to race on, as data. The browser draws it, and the server drives on it to decide the race.</summary>
/// <param name="Id">What its link opens.</param>
/// <param name="Seed">Places the things around the road, the same way every time.</param>
/// <param name="Points">Where the road goes. It leads from point to point and from the last one back to the first, where the start is.</param>
public sealed record Track(
    string Id,
    string Name,
    int Seed,
    IReadOnlyList<RoadPoint> Points,
    Surface Road,
    Ground Ground,
    Walls Walls,
    Sky Sky,
    Weather Weather,
    Lamps Lamps,
    IReadOnlyList<Thing> Things);

/// <param name="X">Metres to the side on the map.</param>
/// <param name="Z">Metres up the map.</param>
/// <param name="Y">Metres above the ground.</param>
/// <param name="W">Metres from edge to edge.</param>
public sealed record RoadPoint(double X, double Z, double Y, double W);

/// <summary>The road itself. Colours are #RRGGBB, here and below, and amounts are 0 to 1.</summary>
/// <param name="Kerb">The two colours of the kerbs in the corners.</param>
/// <param name="Wet">1 is a mirror of water.</param>
public sealed record Surface(RoadKind Kind, string Color, string Lines, string Kerb, string Kerb2, double Wet);

/// <summary>What lies around the road.</summary>
/// <param name="Color2">The second colour of a pattern.</param>
/// <param name="Hills">How much the land rises and falls away from the road.</param>
public sealed record Ground(GroundKind Kind, string Color, string Color2, double Hills);

/// <param name="Glow">How much the stripe on the walls shines by itself.</param>
public sealed record Walls(string Color, string Stripe, double Glow);

/// <param name="SunHeight">Degrees above the horizon. At night this is the moon.</param>
/// <param name="SunSide">Degrees around the map.</param>
/// <param name="Light">How bright the sun or the moon is.</param>
/// <param name="Shade">The colour that shadows lean to.</param>
public sealed record Sky(string Top, string Horizon, string Sun, string Shade, double SunHeight, double SunSide, double Light, double Haze, double Clouds, double Stars);

public sealed record Weather(WeatherKind Kind, double Amount);

/// <summary>Lamps on posts along the road.</summary>
/// <param name="Amount">0 is none and 1 a post every few metres.</param>
public sealed record Lamps(string Color, double Amount);

/// <summary>Something that stands beside the road, built of plain parts.</summary>
/// <param name="Count">How many of it there are.</param>
/// <param name="Vary">How much their sizes differ, 0 to 1.</param>
public sealed record Thing(string Name, Place Place, int Count, double Vary, IReadOnlyList<Part> Parts);

/// <param name="X">Metres from the middle of the thing. Y is up from the ground to the lowest point of the part.</param>
/// <param name="W">Metres wide. H is high and D deep.</param>
/// <param name="Tilt">Degrees it leans over to the right.</param>
/// <param name="Glow">How much it shines by itself, 0 to 1.</param>
/// <param name="Shine">0 is dull like cloth and 1 is polished like metal or glass.</param>
public sealed record Part(Shape Shape, double X, double Y, double Z, double W, double H, double D, double Tilt, string Color, double Glow, double Shine);

/// <summary>The shapes that things.ts can draw.</summary>
public enum Shape
{
    Box,
    Cylinder,
    Cone,
    Ball,
    Ring,
    Pill,
    Dome,
}

/// <summary>Where things stand. things.ts finds the places.</summary>
public enum Place
{
    /// <summary>Close to the walls, facing the road.</summary>
    Beside,

    /// <summary>Anywhere on the land around the road.</summary>
    Around,

    /// <summary>Huge, on the horizon.</summary>
    Far,

    /// <summary>Over the road, like a gate.</summary>
    Over,
}

public enum RoadKind
{
    Asphalt,
    Planks,
    Stone,
}

/// <summary>The grounds that land.ts can draw.</summary>
public enum GroundKind
{
    Grass,
    Sand,
    Rock,
    Snow,
    Water,
    Tiles,
    Checks,
    Planks,
}

/// <summary>What falls or floats in the air. weather.ts draws it.</summary>
public enum WeatherKind
{
    Clear,
    Rain,
    Snow,
    Petals,
    Embers,
    Fireflies,
}
