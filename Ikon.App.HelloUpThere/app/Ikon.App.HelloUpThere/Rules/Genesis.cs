/// <summary>Makes a new world: the same twelve people on a land of its own.</summary>
public static class Genesis
{
    public static World Make(int seed)
    {
        // Mid-morning, with the light from the side
        var world = new World { Seed = seed, Dice = (ulong)seed * 7919, Time = World.DayLength * 0.865 };
        var land = world.Land;
        var village = land.Village;

        Put(world, Kind.Fire, village);
        var around = land.Home.Where(p => p != village).OrderBy(p => Far(p, village)).ToList();
        var ring = around.Where(p => Far(p, village) is > 0.2f and < 0.36f).ToList();

        // The camera looks from the south, so that the doors and the people are in front of the houses
        foreach (var house in Enumerable.Range(1, 5))
        {
            var way = MathF.PI * (0.02f + 0.24f * (house - 1));
            var wish = Land.Away(Land.VillageAt, way, 0.27f);
            Put(world, Kind.Hut, Globe.Nearest(wish, p => ring.Contains(p) && world.At(p) == null && !Globe.Beside[p].Any(b => world.At(b)?.Kind == Kind.Hut))).Look = house;
        }

        foreach (var side in new[] { -0.32f, -0.72f })
        {
            var field = Put(world, Kind.Field, Globe.Nearest(Land.Away(Land.VillageAt, MathF.PI * side, 0.3f), world.IsFree));
            field.Size = side > -0.5f ? 0.3f : 0.55f;
            field.Water = side > -0.5f ? 0 : 0.4f;
        }

        var wild = land.Home.Where(p => Far(p, village) > 0.3f && world.IsFree(p)).ToList();

        // Trees stand together, a few woods and some alone
        foreach (var wood in Enumerable.Range(0, 5).Select(_ => world.Pick(wild)).ToList())
        {
            foreach (var place in Globe.Beside[wood].Append(wood).Where(p => world.IsFree(p) && Far(p, village) > 0.27f && world.Roll() < 0.75))
            {
                Put(world, Kind.Tree, place, 0.55f + (float)world.Roll() * 0.45f, wood % 4);
            }
        }

        Scatter(world, Kind.Tree, 9, wild);
        Scatter(world, Kind.Bush, 9, wild);
        Scatter(world, Kind.Rock, 7, wild);
        Scatter(world, Kind.Flowers, 8, wild);

        foreach (var place in Enumerable.Range(0, Globe.Places.Count).Where(p => land.IsLand(p) && !land.Home.Contains(p) && world.Roll() < 0.4))
        {
            Put(world, world.Roll() < 0.8 ? Kind.Tree : Kind.Rock, place, 0.6f + (float)world.Roll() * 0.4f, 3);
        }

        foreach (var who in Cast.All)
        {
            var person = new Person { Id = who.Id, Place = Globe.Nearest(Land.Away(Land.VillageAt, who.Id * 1.7f, 0.1f + 0.022f * who.Id), world.IsFree), Hunger = 0.1f + 0.5f * (float)world.Roll() };

            foreach (var other in Cast.All.Where(o => o.Id != who.Id))
            {
                person.Likes[other.Id] = who.Ties.ContainsKey(other.Id) ? 45 : 5 + (int)(world.Roll() * 20);
            }

            world.People.Add(person);
        }

        // Where every world begins: two brothers do not speak
        world.Find(Cast.Pim).Likes[Cast.Odd] = -30;
        world.Find(Cast.Odd).Likes[Cast.Pim] = -12;
        world.Find(Cast.Pim).Memories.Add(new Memory(0, "Odd ate my pie. All of it", "", 3, Cast.Odd));
        world.Find(Cast.Odd).Memories.Add(new Memory(0, "Pim stopped talking to me over one pie", "", 3, Cast.Pim));
        world.Find(Cast.Juno).Likes[Cast.Wren] = 80;

        for (var i = 0; i < 4; i++)
        {
            world.Sheep.Add(new Sheep { Id = world.NewId(), Place = Globe.Nearest(Land.Away(Land.VillageAt, -0.4f - i * 0.5f, 0.42f), world.IsFree) });
        }

        for (var i = 0; i < 6; i++)
        {
            world.Clouds.Add(new Cloud { Id = world.NewId(), At = Land.Away(Land.VillageAt, i * 1.05f + 0.5f, 0.75f + (float)world.Roll() * 0.9f) });
        }

        world.RainAfter = world.Time + 110;
        Prayers.Begin(world);
        return world;
    }

    public static float Far(int a, int b) => Globe.Apart(Globe.Places[a], Globe.Places[b]);

    public static Thing Put(World world, Kind kind, int place, float size = 1, int look = 0)
    {
        var thing = new Thing { Id = world.NewId(), Kind = kind, Place = place, Size = size, Look = look };
        world.Things.Add(thing);
        return thing;
    }

    private static void Scatter(World world, Kind kind, int many, IReadOnlyList<int> where)
    {
        for (var i = 0; i < many; i++)
        {
            if (world.Pick(where) is var place && world.IsFree(place))
            {
                Put(world, kind, place, 0.6f + (float)world.Roll() * 0.4f, (int)(world.Roll() * 4));
            }
        }
    }
}
