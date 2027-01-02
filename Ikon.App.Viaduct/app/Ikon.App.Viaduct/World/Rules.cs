/// <summary>Every number the line is held to. The checks and the engineer's briefing both read them here.</summary>
public static class Rules
{
    public const double TightestCurve = 300;
    public const double SteepestGrade = 0.035;
    public const double PlatformLength = 90;
    public const double StationsApart = 700;
    public const double Walk = 500;
    public const double StreetByStation = 80;
    public const double DeckHalfWidth = 4.6;
    public const double BesideBuildings = 1;
    public const double FoundationHalf = 3.5;
    public const double NoiseDistance = 25;
    public const double OverLand = 5;
    public const double OverWater = 4.5;
    public const double SeaRise = 3;
    public const double RailOverGirder = 0.8;

    public const double Budget = 590;
    public const double LessMoney = 0.92;
    public const int HomesWanted = 9000;

    public static readonly Spot WantedStop = new(1644, 3212);
    public const double WantedStopReach = 250;

    // Millions of euros. They are round figures that make the trade-offs felt, not an estimate for a real project
    public const double StationCost = 18;
    public const double PierCost = 0.42;
    public const double WaterPierExtra = 0.45;
    public const double PileCostPerMetre = 0.0088;
    public const double NoiseBarrierCost = 0.0025;
    public const double Contingency = 0.2;

    public static readonly IReadOnlyList<Girder> Girders =
    [
        new("beam", 18, 38, 0.038, 0, _ => 1.9),
        new("box", 35, 95, 0.055, 0, span => Math.Max(2.2, span / 18)),
        new("cable", 90, 220, 0.14, 9, _ => 2.6),
    ];
}

/// <summary>A way to span from one pier to the next.</summary>
/// <param name="CostPerMetre">Millions of euros.</param>
/// <param name="FixedCost">Millions of euros per span, such as the towers of a cable-stayed one.</param>
/// <param name="Depth">How far the girder reaches below the rails, for a span in metres.</param>
public sealed record Girder(string Name, double Shortest, double Longest, double CostPerMetre, double FixedCost, Func<double, double> Depth);
