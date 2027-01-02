/// <summary>What the village builds together, one thing after another.</summary>
public static class Works
{
    // The sixth house is Juno's, who sleeps by the fire until it is there
    private static readonly (Kind Kind, int Look, string Name)[] Plans = [(Kind.Hut, 6, "a house for Juno"), (Kind.Bench, 0, "a bench"), (Kind.Lantern, 0, "a lantern"), (Kind.Boat, 0, "a boat"), (Kind.Lantern, 1, "a second lantern"), (Kind.Bench, 1, "a second bench"), (Kind.Lantern, 2, "a third lantern")];

    /// <summary>The thing that is being built now, or null.</summary>
    public static Thing? Site(World world) => world.Things.Where(t => t.Size < 1 && t.Owner == 0 && t.Kind is (Kind.Hut or Kind.Bench or Kind.Lantern or Kind.Boat or Kind.Shrine)).OrderBy(t => t.Kind != Kind.Shrine).FirstOrDefault();

    public static void Plan(World world)
    {
        if (Site(world) != null || world.Wood < 8)
        {
            return;
        }

        var next = Plans.FirstOrDefault(p => !world.Things.Any(t => t.Kind == p.Kind && t.Look == p.Look && t.Owner == 0));

        if (next.Name == null)
        {
            return;
        }

        var land = world.Land;
        var place = Globe.Nearest(Land.Away(Land.VillageAt, (float)world.Roll() * MathF.Tau, next.Kind == Kind.Lantern ? 0.16f : 0.36f), p => world.IsFree(p) && land.Home.Contains(p) && (next.Kind != Kind.Boat || land.IsShore(p)));
        Genesis.Put(world, next.Kind, place, 0.1f, next.Look);
        world.Wood -= 8;
    }

    /// <summary>Begins or decorates the shrine, which shows what people believe.</summary>
    public static void Honour(World world, Belief belief)
    {
        var place = world.Things.Where(t => t.Kind == Kind.Shrine).Select(t => t.Place).DefaultIfEmpty(world.Land.Village).Last();
        var spot = Globe.Nearest(Globe.Places[place], p => world.IsFree(p) && world.Land.Home.Contains(p) && Genesis.Far(p, world.Land.Village) > 0.13f);

        // A small one for every belief, the newest three
        var shrines = world.Things.Where(t => t.Kind == Kind.Shrine).ToList();

        if (shrines.Count >= 3)
        {
            world.Things.Remove(shrines[0]);
            spot = shrines[0].Place;
        }

        var shrine = Genesis.Put(world, Kind.Shrine, spot, 0.2f, (int)belief.Sign);
        shrine.God = belief.God;
    }

    public static void Build(World world, Person person)
    {
        if (Site(world) is not { } site || Genesis.Far(site.Place, person.Place) > 0.3f)
        {
            return;
        }

        site.Size = Math.Min(1, site.Size + (site.Kind == Kind.Shrine ? 0.3f : 0.16f));

        if (site.Size < 1)
        {
            return;
        }

        world.Cues.Enqueue(new Cue(CueKind.Rise, person.Id, At: Globe.Places[site.Place]));
        var name = site.Kind == Kind.Shrine ? "a small shrine" : Plans.First(p => p.Kind == site.Kind && p.Look == site.Look).Name;
        world.Tell(Sign.Word, site.God, $"{person.Who.Name} finished building {name}", 3, person.Id);
        Life.Remember(world, person, new Memory(world.Day, $"I finished building {name}", site.God, 2));
    }
}
