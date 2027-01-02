public enum Goal { Wreck, Patrol, Storm }

public enum Length { Short, Medium, Long }

public enum First { Brass, Quiet, Lucky, Midnight, Copper, Stubborn, Salty, Little, Last, Green, Crooked, Sleepy }

public enum Second { Kettle, Lantern, Marigold, Whistle, Anchor, Teaspoon, Compass, Herring, Bell, Button, Pelican, Biscuit }

/// <summary>What an AI may choose for a new mission. Every number of the dive is worked out from these choices by MissionMaker.</summary>
public sealed class MissionDesign
{
    public Goal Goal { get; set; }

    public Length Length { get; set; }

    [System.ComponentModel.Description("How much breaks on the way, 1 (little) to 5 (a lot)")]
    public int Trouble { get; set; } = 3;

    [System.ComponentModel.Description("How deep the dive goes, 1 (shallow) to 3 (deep)")]
    public int Deep { get; set; } = 2;

    public bool HasWhale { get; set; }

    public bool HasRocks { get; set; }

    [System.ComponentModel.Description("The first word of the mission's name")]
    public First First { get; set; }

    [System.ComponentModel.Description("The second word of the mission's name")]
    public Second Second { get; set; }
}

/// <summary>Builds a mission from pieces.</summary>
public static class MissionMaker
{
    /// <param name="seed">Decides where things are and when they break.</param>
    public static Mission Build(MissionDesign design, int seed, string id)
    {
        var random = new Random(seed);
        var trouble = Math.Clamp(design.Trouble, 1, 5);
        var deep = Math.Clamp(design.Deep, 1, 3);
        var reach = design.Length switch { Length.Short => 950.0, Length.Medium => 1150, _ => 1350 };
        var cruise = 40 + deep * 20.0;
        var things = new List<Thing>();
        var legs = new List<Leg>();
        Storm? storm = null;
        double layer = 0, battery = 80, air = 20.5, cap = 1;
        var bend = (random.NextDouble() - 0.5) * 300;
        string brief;

        switch (design.Goal)
        {
            case Goal.Wreck:
                var bottom = 90 + deep * 25.0;
                things.Add(new Thing(Kind.Wreck, bend, reach, bend, reach));
                legs.Add(new Leg(LegKind.Transit, bend * 0.4, reach * 0.5, cruise - 15, cruise + 15));
                legs.Add(new Leg(LegKind.Hold, bend, reach, bottom - 20, bottom + 15, 20));
                brief = "Find the wreck, hover beside it, and come home.";
                break;

            case Goal.Patrol:
                layer = 70 + deep * 10.0;
                things.Add(new Thing(Kind.Patrol, -380, reach * 0.55, 380, reach * 0.55, 5));
                legs.Add(new Leg(LegKind.Transit, 0, reach * 0.3, 35, 60));
                legs.Add(new Leg(LegKind.Transit, bend * 0.3, reach * 0.8, layer + 15, layer + 50));
                legs.Add(new Leg(LegKind.Transit, bend, reach, cruise - 15, cruise + 15));
                brief = "A patrol boat is listening. Get under the cold layer and creep past.";
                break;

            default:
                (battery, cap) = (24, 0.32);
                storm = new Storm(1, 1, 0.5 + trouble * 0.08, random.Next(360));
                legs.Add(new Leg(LegKind.Transit, 0, reach * 0.3, cruise - 15, cruise + 15));
                legs.Add(new Leg(LegKind.Snorkel, 0, reach * 0.3, 0, 0, 55 + deep * 8));
                legs.Add(new Leg(LegKind.Transit, bend, reach * 0.85, cruise - 15, cruise + 15));
                brief = "The reactor is limping and the battery is low. Come up into the storm, charge, and get home.";
                break;
        }

        legs.Add(new Leg(LegKind.Surface, legs[^1].X, legs[^1].Y, 0, 0));

        if (design.HasWhale)
        {
            things.Add(new Thing(Kind.Whale, 420, reach * 0.35, -420, reach * 0.45, 3));
        }

        if (design.HasRocks)
        {
            things.Add(new Thing(Kind.Rocks, bend * 0.25 + 30, reach * 0.66, 0, 0, 0, Top: cruise - 30));
        }

        var hazards = new List<Hazard>();
        var span = reach / 4.2;

        for (var i = 0; i < trouble; i++)
        {
            var at = 35 + (i + 0.3 + random.NextDouble() * 0.5) * (span / trouble);
            var kind = i % 3 == 1 ? HazardKind.Fire : i == 3 ? HazardKind.Surge : HazardKind.Leak;
            hazards.Add(new Hazard(kind, Math.Round(at), (Space)random.Next(4), 0.3 + random.NextDouble() * 0.3));
        }

        brief += design.HasRocks ? " There are rocks on the way." : "";
        var name = $"The {design.First} {design.Second}";
        return MissionRules.Check(new Mission(id, name, brief, legs, hazards, things, layer, Storm: storm, StartBattery: battery, StartAir: air, ReactorCap: cap, Par: reach / 3.6 + 110 + (design.Goal == Goal.Storm ? 60 : 0)));
    }
}

/// <summary>The limits a mission has to be within, whoever designed it.</summary>
public static class MissionRules
{
    public const int MostLegs = 6;
    public const int MostHazards = 6;
    public const int MostThings = 5;
    public const double DeepestOrder = 170;

    /// <summary>Brings every number within the limits, and drops what does not fit.</summary>
    public static Mission Check(Mission mission)
    {
        var legs = mission.Legs.Where(l => l.Kind != LegKind.Surface).Take(MostLegs - 1).Select(l =>
        {
            var shallow = Math.Clamp(l.DepthMin, 0, DeepestOrder - 20);
            return l with { X = Math.Clamp(l.X, -900, 900), Y = Math.Clamp(l.Y, 0, 1800), DepthMin = shallow, DepthMax = Math.Clamp(l.DepthMax, shallow + 20, DeepestOrder), Seconds = Math.Clamp(l.Seconds, 0, 90) };
        }).ToList();
        var last = legs.Count > 0 ? legs[^1] : new Leg(LegKind.Transit, 0, 600, 40, 70);

        if (legs.Count == 0)
        {
            legs.Add(last);
        }

        legs.Add(new Leg(LegKind.Surface, last.X, last.Y, 0, 0));
        var hazards = mission.Hazards.Take(MostHazards).Select(h => h with { At = Math.Clamp(h.At, 25, 420), Size = Math.Clamp(h.Size, 0.15, 0.7), Where = (Space)Math.Clamp((int)h.Where, 0, 3) }).OrderBy(h => h.At).ToList();
        var things = mission.Things.Take(MostThings).Select(t => t with { Knots = t.Kind is Kind.Wreck or Kind.Rocks ? 0 : Math.Clamp(t.Knots, 1, 7), Top = Math.Clamp(t.Top, 20, 150) }).ToList();
        var storm = mission.Storm is { } s && s.FromLeg < legs.Count - 1 ? s with { Strength = Math.Clamp(s.Strength, 0.2, 1), ToLeg = Math.Min(s.ToLeg, legs.Count - 2) } : null;
        return mission with
        {
            Legs = legs, Hazards = hazards, Things = things, Storm = storm, Layer = mission.Layer <= 0 ? 0 : Math.Clamp(mission.Layer, 50, 120), Seabed = 340,
            StartDepth = Math.Clamp(mission.StartDepth, 5, 100), StartBattery = Math.Clamp(mission.StartBattery, 20, 100), StartAir = Math.Clamp(mission.StartAir, 17, 21), ReactorCap = Math.Clamp(mission.ReactorCap, 0.3, 1),
            Par = Math.Clamp(mission.Par, 240, 480),
        };
    }
}

/// <summary>Proves that a mission can be survived before anybody plays it: a steady computer crew dives it several times.</summary>
public static class Proof
{
    public const int Dives = 5;
    public const int Attempts = 8;
    public const double Shortest = 240;
    public const double Longest = 480;

    /// <param name="IsTooLong">The crew ran out of time or air, and the hull did not give way.</param>
    public sealed record Verdict(bool IsSurvivable, int Survived, double Seconds, bool IsTooLong);

    public static Verdict Try(Mission mission)
    {
        var (survived, seconds) = (0, 0.0);

        // A dive that is lost, or that takes longer than a mission may, settles it: the rest need not be dived
        for (var seed = 1; seed <= Dives; seed++)
        {
            var result = Trial.Run(mission, Skill.Steady, seed, Longest + 1);

            if (result.Ending != Ending.Surfaced)
            {
                return new Verdict(false, survived, 0, IsTooLong: result.Ending != Ending.Crushed);
            }

            survived++;
            seconds += result.Seconds / Dives;
        }

        return new Verdict(true, survived, seconds, IsTooLong: false);
    }

    /// <summary>Makes a mission easier until the steady crew survives it every time and gets home in time.</summary>
    /// <param name="attempts">How often it is tried, each time a little easier.</param>
    /// <returns>The mission as it may be played, or null when it cannot be saved.</returns>
    public static Mission? Repair(Mission mission, int attempts = Attempts)
    {
        mission = MissionRules.Check(mission);

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            var verdict = Try(mission);

            if (verdict.IsSurvivable)
            {
                // The mission's time is 45 seconds longer than the steady crew needs, and never less than the shortest dive
                return mission with { Par = Math.Clamp(verdict.Seconds + 45, Shortest, Longest) };
            }

            mission = Ease(mission, verdict.IsTooLong);
        }

        return null;
    }

    private static Mission Ease(Mission mission, bool isTooLong)
    {
        if (isTooLong)
        {
            // The whole chart shrinks towards the start
            return mission with
            {
                Legs = [.. mission.Legs.Select(l => l with { X = l.X * 0.8, Y = l.Y * 0.8, Seconds = l.Seconds * 0.8 })],
                Things = [.. mission.Things.Select(t => t with { X = t.X * 0.8, Y = t.Y * 0.8, ToX = t.ToX * 0.8, ToY = t.ToY * 0.8 })],
            };
        }

        if (mission.Hazards.Count > 0)
        {
            return mission with { Hazards = [.. mission.Hazards.OrderByDescending(h => h.Size).Skip(1).OrderBy(h => h.At)] };
        }

        return mission with
        {
            Things = [.. mission.Things.Where(t => t.Kind is not (Kind.Rocks or Kind.Whale))],
            Storm = mission.Storm is { } storm ? storm with { Strength = storm.Strength * 0.7 } : null,
            ReactorCap = Math.Min(1, mission.ReactorCap + 0.15),
            StartBattery = Math.Min(100, mission.StartBattery + 15),
        };
    }
}

/// <summary>The missions that need no AI. The first is the one a new crew gets.</summary>
public static class ReadyMissions
{
    public static IReadOnlyList<Mission> All { get; } =
    [
        MissionRules.Check(new Mission("marigold", "The Marigold", "Find the wreck, hover beside it, and come home.",
            [new Leg(LegKind.Transit, 40, 480, 45, 75), new Leg(LegKind.Hold, 150, 1000, 105, 140, 20)],
            [new Hazard(HazardKind.Leak, 55, Space.Bow, 0.35), new Hazard(HazardKind.Fire, 150, Space.Reactor, 0.3), new Hazard(HazardKind.Leak, 235, Space.Aft, 0.45)],
            [new Thing(Kind.Wreck, 150, 1000, 150, 1000), new Thing(Kind.Whale, 420, 380, -380, 520, 3)], Par: 420)),
        MissionRules.Check(new Mission("lamp", "Under the Lamp", "A patrol boat is listening. Get under the cold layer and creep past.",
            [new Leg(LegKind.Transit, 0, 330, 35, 60), new Leg(LegKind.Transit, 60, 900, 105, 140), new Leg(LegKind.Transit, 120, 1150, 50, 80)],
            [new Hazard(HazardKind.Leak, 95, Space.Control, 0.4), new Hazard(HazardKind.Surge, 170, Space.Reactor, 0.6), new Hazard(HazardKind.Fire, 250, Space.Bow, 0.3), new Hazard(HazardKind.Leak, 300, Space.Reactor, 0.35)],
            [new Thing(Kind.Patrol, -380, 640, 380, 640, 5), new Thing(Kind.Rocks, 110, 1040, 0, 0, 0, Top: 40)], Layer: 90, Par: 450)),
        MissionRules.Check(new Mission("storm", "Storm on Top", "The reactor is limping and the battery is low. Come up into the storm, charge, and get home.",
            [new Leg(LegKind.Transit, 0, 320, 50, 80), new Leg(LegKind.Snorkel, 0, 320, 0, 0, 70), new Leg(LegKind.Transit, 100, 1000, 50, 80)],
            [new Hazard(HazardKind.Leak, 40, Space.Control, 0.3), new Hazard(HazardKind.Fire, 150, Space.Aft, 0.3), new Hazard(HazardKind.Leak, 260, Space.Bow, 0.4)],
            [new Thing(Kind.Whale, -400, 700, 400, 760, 3)], Storm: new Storm(1, 1, 0.8, 70), StartDepth: 60, StartBattery: 24, ReactorCap: 0.32, Par: 460)),
    ];

    public static Mission Of(string? id) => All.FirstOrDefault(m => m.Id == id) ?? All[0];
}
