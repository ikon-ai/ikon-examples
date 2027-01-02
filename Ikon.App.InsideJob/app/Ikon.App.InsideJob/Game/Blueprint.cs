/// <summary>A place in a building or in its garden: metres east and south of the north-west corner.</summary>
public readonly record struct Spot(int Floor, float X, float Z)
{
    public float To(Spot other) => MathF.Sqrt((X - other.X) * (X - other.X) + (Z - other.Z) * (Z - other.Z));
}

public enum Errand
{
    /// <summary>The sneaker brings a thing back to where it belongs.</summary>
    Return,

    /// <summary>The sneaker fetches something of their own.</summary>
    Fetch,
}

public enum DoorKind
{
    /// <summary>A wide opening without a door.</summary>
    Arch,
    Door,

    /// <summary>Opens with some seconds of fiddling, or at once for the crew.</summary>
    Locked,
}

/// <param name="Letter">Its place in the maps of the floors.</param>
/// <param name="Ground">wood, tiles, checker, carpet, stone, metal or grass.</param>
/// <param name="IsLit">Whether its lamps are on when the job begins.</param>
public sealed record Room(char Letter, int Floor, string Name, string Ground, string GroundColor, string WallColor, bool IsLit = true, string LampColor = "#FFB56B");

/// <param name="At">Where along the wall that the two rooms share, 0 to 1. '.' is the garden.</param>
public sealed record DoorPlan(int Floor, char From, char To, DoorKind Kind, float At = 0.5f);

/// <param name="X">Tiles from the west wall of the room to the prop's west side.</param>
/// <param name="Z">Tiles from the north wall of the room to the prop's north side.</param>
/// <param name="Turn">Quarter turns to the right. A prop that isn't turned faces south.</param>
public sealed record Placed(int Floor, char Room, string Kind, int X, int Z, int Turn = 0, string? Color = null);

/// <param name="X">Tiles from the west wall of the room.</param>
/// <param name="Wait">Seconds spent there.</param>
/// <param name="Face">Where the guard looks meanwhile, in quarter turns from south to the west. Null looks round.</param>
public sealed record Stop(char Room, int X, int Z, float Wait = 3, int? Face = null);

/// <param name="Shape">tall, round, small or broad.</param>
/// <param name="Trust">0 believes nobody, 10 believes anybody.</param>
/// <param name="Knows">Facts that make a good story believable and show that a bad one is false.</param>
public sealed record GuardCard(string Name, int Floor, string Voice, string Shape, string Coat, int Trust, string Character, string Knows, IReadOnlyList<Stop> Route);

/// <summary>Everything about a building, written by hand or by the AI. <see cref="Plan"/> makes the walls and floors from it.</summary>
/// <param name="Maps">For each floor its rows, one letter for each cell of 5 by 5 metres.</param>
/// <param name="Thing">Which model: see <see cref="Catalog.Things"/>.</param>
/// <param name="ThingName">With an article, as in "the baker's lost recipe".</param>
/// <param name="Task">What to do, in a few words.</param>
/// <param name="Items">What lies about to be picked up and makes a story easier to believe.</param>
/// <param name="Chatter">What the guards say to each other.</param>
public sealed record Blueprint(
    string Id,
    string Name,
    Errand Errand,
    string Thing,
    string ThingName,
    string Story,
    string Task,
    IReadOnlyList<IReadOnlyList<string>> Maps,
    IReadOnlyList<Room> Rooms,
    IReadOnlyList<DoorPlan> Doors,
    IReadOnlyList<Placed> Props,
    Placed Goal,
    IReadOnlyList<Placed> Items,
    Placed Stairs,
    Placed? Lift,
    IReadOnlyList<GuardCard> Guards,
    IReadOnlyList<string> Chatter);
