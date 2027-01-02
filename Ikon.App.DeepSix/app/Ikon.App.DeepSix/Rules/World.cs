/// <summary>The four places to work at. The numbers go to the pages (state.ts).</summary>
public enum Station { Helm, Engine, Sonar, Repairs }

/// <summary>The four compartments, from the bow back. Sonar sits in the bow, the helm in the control room, the engine panel by the reactor, and the pump is aft.</summary>
public enum Space { Bow, Control, Reactor, Aft }

/// <summary>Everything a hand can move. The numbers go to the pages (state.ts).</summary>
public enum Control
{
    /// <summary>-1 dives, 1 rises.</summary>
    Planes,

    /// <summary>-1 blows the tanks, 1 floods them.</summary>
    Ballast,
    Rudder,

    /// <summary>0 to 4: stop, slow, half, full, flank.</summary>
    Telegraph,
    Rods,
    Motors,
    Pumps,
    Hydrophones,
    Air,
    Vent,
    Bearing,

    /// <summary>The value is the Kind that the operator believes it is.</summary>
    Name,
    Ping,
    GoTo,
    PumpAt,
    Patch,
    Douse,
    Crank,
}

public enum Kind { Patrol, Whale, Wreck, Rocks }

public enum Ending { None, Surfaced, Crushed, NoAir, OutOfTime }

public enum LegKind
{
    /// <summary>Get within reach of a point.</summary>
    Transit,

    /// <summary>Hover by the wreck, inside the depth band, for some seconds.</summary>
    Hold,

    /// <summary>Stay on the surface for some seconds, so that the diesel can charge the battery.</summary>
    Snorkel,

    /// <summary>Come up. The last leg of every mission.</summary>
    Surface,
}

/// <param name="DepthMin">The shallow end of the depth the captain wants here, in metres.</param>
public sealed record Leg(LegKind Kind, double X, double Y, double DepthMin, double DepthMax, double Seconds = 0);

public enum HazardKind { Leak, Fire, Surge }

/// <param name="At">Seconds into the dive.</param>
/// <param name="Size">0 to 1.</param>
public sealed record Hazard(HazardKind Kind, double At, Space Where, double Size);

/// <summary>Something in the sea. It goes back and forth between its two points; a wreck and rocks have one point.</summary>
/// <param name="Top">For rocks, how far below the surface their top is.</param>
public sealed record Thing(Kind Kind, double X, double Y, double ToX, double ToY, double Knots = 0, double Top = 0);

/// <param name="FromLeg">The first leg with the storm overhead.</param>
/// <param name="Strength">0 to 1.</param>
/// <param name="From">Where the waves come from, in degrees.</param>
public sealed record Storm(int FromLeg, int ToLeg, double Strength, double From);

/// <summary>A dive: where to go, what is out there, and what breaks when.</summary>
/// <param name="Layer">The depth of the layer of cold water that sound hardly passes, or 0 for none.</param>
/// <param name="ReactorCap">How much of its power the reactor can still give, 0 to 1.</param>
public sealed record Mission(string Id, string Name, string Brief, IReadOnlyList<Leg> Legs, IReadOnlyList<Hazard> Hazards, IReadOnlyList<Thing> Things, double Layer = 0, double Seabed = 340, Storm? Storm = null,
    double StartDepth = 20, double StartBattery = 80, double StartAir = 20.5, double ReactorCap = 1, double Par = 400);

/// <summary>Something that happened in a step, for the pages, the captain and the log.</summary>
public enum What
{
    LeakSprung, LeakPatched, FireStarted, FireOut, Flooded, Scram, ScramOver, Pinged, NamedRight, NamedWrong, Heard, Shaken, Charge, HullGroan, RockHit, BottomHit, LegDone, StormBegan, StormOver, Ended,
}

/// <param name="Where">A Space, a Kind, an Ending or the number of a leg, as the kind of happening has it.</param>
public readonly record struct Happening(What What, int Where = 0, double Value = 0);

public static class Controls
{
    public static Station StationOf(Control control) => control switch
    {
        <= Control.Telegraph => Station.Helm,
        <= Control.Vent => Station.Engine,
        <= Control.Ping => Station.Sonar,
        _ => Station.Repairs,
    };

    public static readonly int Count = Enum.GetValues<Control>().Length;

    /// <summary>The controls that only work while a hand is on them: they go back by themselves when it lets go.</summary>
    public static IReadOnlyList<Control> Sprung { get; } = [Control.Ballast, Control.Rudder, Control.Vent, Control.Patch, Control.Douse];
}

/// <summary>Angles in degrees, the way a compass has them.</summary>
public static class Angles
{
    /// <summary>The bearing from one point to another: 0 is up the chart, 90 to the right.</summary>
    public static double Bearing(double fromX, double fromY, double toX, double toY) => Wrap(Math.Atan2(toX - fromX, toY - fromY) * 180 / Math.PI);

    public static double Wrap(double degrees) => ((degrees % 360) + 360) % 360;

    /// <summary>The shortest turn from one heading to another, -180 to 180.</summary>
    public static double Turn(double from, double to) => Wrap(to - from + 180) - 180;
}
