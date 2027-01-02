/// <summary>Missions and dives that the tests share.</summary>
public static class Stands
{
    /// <summary>Open water with nothing in it and nothing that breaks: one long leg, far away.</summary>
    public static Mission Calm(IReadOnlyList<Thing>? things = null, double layer = 0, double startDepth = 60, Storm? storm = null, IReadOnlyList<Leg>? legs = null) =>
        new("calm", "Calm", "", legs ?? [new Leg(LegKind.Transit, 0, 5000, 40, 80), new Leg(LegKind.Surface, 0, 5000, 0, 0)], [], things ?? [], layer, StartDepth: startDepth, Storm: storm);

    public static Dive Dive(Mission? mission = null) => new(mission ?? Calm(), 1);

    public static List<Happening> Run(this Dive dive, double seconds)
    {
        var happened = new List<Happening>();

        for (var i = 0; i < (int)Math.Round(seconds / global::Dive.Dt); i++)
        {
            happened.AddRange(dive.Step());
        }

        return happened;
    }

    /// <summary>A boat that lies still in the water: engines stopped, tanks as they are.</summary>
    public static Dive Stopped(Mission? mission = null)
    {
        var dive = Dive(mission);
        dive.Set(Control.Telegraph, 0);
        dive.Run(40);
        return dive;
    }
}
