/// <param name="Riddle">What the riders read first. It never names the place.</param>
/// <param name="Hint">A plainer line for riders who ask.</param>
public sealed record Clue(string PlaceId, string Riddle, string Hint);

/// <summary>A chain of clues, solved by riding to each place in turn.</summary>
/// <param name="Start">Where the riders set off, so that everybody who rides it later has the same way to go.</param>
/// <param name="Heading">Which way they face: radians, 0 = north, clockwise.</param>
public sealed record Hunt(string Id, string Title, Spot Start, float Heading, IReadOnlyList<Clue> Clues)
{
    /// <summary>Whether its words have been checked for all ages. A hunt that was kept or shared before that check existed gets it when it is next begun.</summary>
    public bool IsChecked { get; init; }

    /// <summary>Everything in it that an AI wrote, to check at once.</summary>
    public string Words => string.Join("\n", Clues.SelectMany(c => new[] { c.Riddle, c.Hint }).Prepend(Title));
}

/// <param name="Seconds">When it was found, on the hunt's clock.</param>
public sealed record Found(string PlaceId, int Rider, double Seconds);

/// <summary>A hunt that is being ridden.</summary>
/// <param name="Help">How many times the riders asked for help with the clue they are on.</param>
/// <param name="Helps">How many times they asked in the whole hunt.</param>
/// <param name="Began">When somebody first pedalled. The clock waits for that.</param>
/// <param name="ToBeat">Seconds, when the hunt came with a time.</param>
public sealed record Run(Hunt Hunt, int Number, double? ToBeat = null)
{
    public ImmutableList<Found> Found { get; init; } = [];
    public int Help { get; init; }
    public int Helps { get; init; }
    public DateTimeOffset? Began { get; init; }

    /// <summary>The final time, with the seconds that help cost.</summary>
    public double? Seconds { get; init; }

    public bool IsDone => Found.Count >= Hunt.Clues.Count;
    public Clue? Clue => IsDone ? null : Hunt.Clues[Found.Count];
}

/// <summary>A hunt the room has ridden before.</summary>
/// <param name="RiddenOn">The day it was last finished or begun again, as <see cref="DateOnly.DayNumber"/>.</param>
public sealed record Ridden(Hunt Hunt, double Best, int RiddenOn = 0);

/// <summary>The part of the map that the place is in.</summary>
/// <param name="IsExact">The riders have asked so often that they are shown the place itself.</param>
public sealed record SearchArea(float X, float Y, float Radius, bool IsExact);
