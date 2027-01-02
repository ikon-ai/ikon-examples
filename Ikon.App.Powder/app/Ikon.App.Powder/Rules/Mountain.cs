/// <summary>A mountain to ride down, as data. The browser draws it, and the server rides it to decide the race.</summary>
/// <param name="Id">What its link opens.</param>
/// <param name="Seed">Places the trees and shapes the snow, the same way every time.</param>
/// <param name="Length">Metres from the start to the finish.</param>
/// <param name="Bumps">How much the snow rolls, 0 to 1.</param>
/// <param name="Shape">How the run goes, at even distances from the start to the finish.</param>
public sealed record Mountain(
    string Id,
    string Name,
    int Seed,
    int Length,
    double Bumps,
    IReadOnlyList<Bend> Shape,
    IReadOnlyList<Gate> Gates,
    IReadOnlyList<Jump> Jumps,
    Trees Trees,
    Look Look,
    Weather Weather);

/// <param name="Pitch">How steep, in degrees.</param>
/// <param name="Width">Metres from edge to edge.</param>
/// <param name="Turn">Which way the run goes, in degrees. To the right is positive.</param>
public sealed record Bend(double Pitch, double Width, double Turn);

/// <param name="At">Where, from 0 at the start to 1 at the finish.</param>
/// <param name="Side">-1 is the left edge and 1 the right edge.</param>
public sealed record Gate(double At, double Side);

/// <param name="Size">0 is a small jump and 1 the largest.</param>
public sealed record Jump(double At, double Side, double Size);

/// <param name="Amount">How many stand beside the run, 0 to 1.</param>
/// <param name="OnSlope">How many stand on the run itself, 0 to 1.</param>
public sealed record Trees(TreeKind Kind, string Color, double Amount, double OnSlope);

/// <summary>Light and colours. Colours are #RRGGBB, and amounts are 0 to 1.</summary>
/// <param name="SunHeight">Degrees above the horizon. At night this is the moon.</param>
/// <param name="SunSide">Degrees from straight ahead. To the right is positive.</param>
/// <param name="Light">How bright the sun or the moon is.</param>
/// <param name="Shade">The colour of the shadows on the snow.</param>
/// <param name="Accent">The colour of the gates and the finish.</param>
/// <param name="Glow">The colour of what glows by itself in the snow, such as lava.</param>
public sealed record Look(
    double SunHeight,
    double SunSide,
    string Sun,
    double Light,
    string Sky,
    string Horizon,
    string Shade,
    string Snow,
    string Accent,
    string Glow,
    double GlowAmount,
    double Haze,
    double Clouds,
    double Stars,
    double Aurora,
    PeakKind Peaks);

/// <param name="Wind">-1 blows to the left and 1 to the right.</param>
public sealed record Weather(WeatherKind Kind, double Amount, double Wind);

/// <summary>The trees that trees.ts can draw.</summary>
public enum TreeKind
{
    Pine,
    Birch,
    Bare,
    Candy,
    Crystal,
    Mushroom,
    Palm,
}

/// <summary>The mountains far away that sky.ts can draw.</summary>
public enum PeakKind
{
    Alps,
    Volcano,
    Domes,
    Spires,
}

/// <summary>What falls or floats in the air. weather.ts draws it.</summary>
public enum WeatherKind
{
    Clear,
    Snow,
    Embers,
    Petals,
    Fireflies,
}
