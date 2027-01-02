/// <summary>A point in site metres.</summary>
public readonly record struct Spot(double X, double Y)
{
    public double To(Spot other) => Geo.Dist(X, Y, other.X, other.Y);
}

/// <summary>What a person decides, and all that is saved: where the line bends between its two ends, and what they changed about the world.</summary>
public sealed record Plan
{
    public const int MostBends = 14;

    // Beside Kalasatama metro and the Viikin tiedepuisto tram stop, on the nearest ground clear of buildings
    public static readonly Spot Start = new(1664, 963);
    public static readonly Spot End = new(3356, 5139);

    public IReadOnlyList<Spot> Bends { get; init; } = [];
    public IReadOnlyList<string> WhatIfs { get; init; } = [];

    /// <summary>The line a newcomer meets: the quick one, which runs into homes and stands in the bird bay.</summary>
    public static Plan First => new() { Bends = [new(1960, 2350), new(2420, 3900)] };

    /// <summary>Whether it is the line that everybody starts with, which nobody needs to keep.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsFirst => WhatIfs.Count == 0 && Bends.SequenceEqual(First.Bends);

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<Spot> Points => [Start, .. Bends, End];

    public Plan Toggle(string whatIf) => this with { WhatIfs = WhatIfs.Contains(whatIf) ? [.. WhatIfs.Where(w => w != whatIf)] : [.. WhatIfs, whatIf] };
}

/// <summary>Something that can change while a line is planned, and what it changes in the rules.</summary>
public sealed record WhatIf(string Id, string Title)
{
    public const string Budget = "budget";
    public const string Sea = "sea";
    public const string Stop = "stop";

    public static readonly IReadOnlyList<WhatIf> All =
    [
        new(Budget, "Less money"),
        new(Sea, "Higher sea"),
        new(Stop, "A stop in Arabianranta"),
    ];
}
