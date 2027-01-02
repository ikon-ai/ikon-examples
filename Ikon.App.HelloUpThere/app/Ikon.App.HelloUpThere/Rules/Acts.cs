/// <summary>What gods can do with their hands. Each act checks the rules, changes the world and says why it can't be done otherwise.</summary>
public static class Acts
{
    private const int MostStars = 60;
    private const int MostClouds = 5;
    private const int MostThings = 190;
    private const float Near = 0.17f;

    /// <summary>Hangs up a rain cloud. Returns why not, or null when it is done.</summary>
    public static string? Rain(World world, string god, Vector3 at)
    {
        if (world.Clouds.Count(c => c.God.Length > 0) >= MostClouds)
        {
            return "There are enough rain clouds for now";
        }

        world.Clouds.Add(new Cloud { Id = world.NewId(), At = Vector3.Normalize(at), Rain = 24, God = god });
        Witness(world, at, $"{Life.Capital(world.NameOf(god))} hung a rain cloud over us", god, 2, 0.4f);
        Prayers.Answer(world, god, Need.Rain, at);
        return null;
    }

    public static string? Seed(World world, string god, Vector3 at)
    {
        var place = Globe.Nearest(at);

        if (!world.Land.IsLand(place))
        {
            return "Seeds need land";
        }

        place = Globe.Beside[place].Prepend(place).FirstOrDefault(world.IsFree, -1);

        if (place < 0)
        {
            return "There is no room for a tree here";
        }

        if (world.Things.Count >= MostThings)
        {
            return "The world is full of trees";
        }

        var tree = Genesis.Put(world, Kind.Tree, place, 0.22f, (int)(world.Roll() * 4));
        tree.God = god;
        world.Cues.Enqueue(new Cue(CueKind.Sprout, At: Globe.Places[place], God: god));
        Witness(world, at, $"{Life.Capital(world.NameOf(god))} dropped a seed and a tree came up", god, 2, 0.35f);
        Prayers.Answer(world, god, Need.Tree, at);
        return null;
    }

    public static string? Light(World world, string god, Vector3 at)
    {
        if (world.Stars.Count >= MostStars)
        {
            return "The sky is full of stars";
        }

        var star = new Star(world.NewId(), Vector3.Normalize(at), god);
        world.Stars.Add(star);
        world.Cues.Enqueue(new Cue(CueKind.Spark, At: star.At, God: god));
        Witness(world, Land.VillageAt, $"{Life.Capital(world.NameOf(god))} lit a new star", god, 3, 0.25f);

        if (world.Stars.Count is 1 or 10 or 25)
        {
            world.Tell(Sign.Star, god, world.Stars.Count == 1 ? $"{Life.Capital(world.NameOf(god))} lit a star that was not there before" : $"There were {world.Stars.Count} new stars in the sky", 4, 0);
        }

        Prayers.Answer(world, god, Need.Star, at);
        return null;
    }

    public static string? DropFish(World world, string god, Vector3 at)
    {
        var place = Globe.Nearest(at);

        if (!world.Land.IsLand(place))
        {
            world.Cues.Enqueue(new Cue(CueKind.Splash, At: Vector3.Normalize(at), God: god));
            return null;
        }

        world.Food += 1;
        var hit = world.People.Where(p => p.HeldBy.Length == 0 && p.Doing != Doing.Sleep).MinBy(p => Globe.Apart(PlaceOf(p), at));
        var isHit = hit != null && Globe.Apart(PlaceOf(hit), at) < Near;
        world.Cues.Enqueue(new Cue(isHit ? CueKind.Bonk : CueKind.Splash, isHit ? hit!.Id : 0, At: Vector3.Normalize(at), God: god));

        if (isHit && hit != null)
        {
            Fall(world, hit);
            Life.Remember(world, hit, new Memory(world.Day, $"{Life.Capital(world.NameOf(god))} threw a fish at my head", god, 4));
            Life.Trust(hit, god, hit.Id is Cast.Barlo or Cast.Sorrel or Cast.Bruna ? 6 : -4);
            world.Tell(Sign.Fish, god, $"{Life.Capital(world.NameOf(god))} threw a fish and it hit {hit.Who.Name} on the head", 4, hit.Id);
        }
        else
        {
            Witness(world, at, $"{Life.Capital(world.NameOf(god))} threw us a fish", god, 2, 0.35f);

            if (world.IsFree(place))
            {
                Genesis.Put(world, Kind.Fish, place).God = god;
            }
        }

        // A fish that hits somebody else is not an answer
        if (!isHit || hit!.Id == world.Prayer?.Who)
        {
            Prayers.Answer(world, god, Need.Fish, at);
        }

        return null;
    }

    /// <summary>Takes hold of a person, a rock, a sheep or a cloud. Ids are unique across all of them.</summary>
    public static string? Grab(World world, string god, int id)
    {
        if (id <= world.People.Count && id > 0)
        {
            var person = world.Find(id);

            if (person.HeldBy.Length > 0)
            {
                return "Somebody else has hold of them";
            }

            person.HeldBy = god;
            person.HeldAt = PlaceOf(person);
            person.Way = [];
            person.Step = 0;
            (person.Doing, person.Next, person.With, person.IsOnVow, person.Carry) = (Doing.Held, Doing.Idle, 0, false, Carry.None);
            world.Cues.Enqueue(new Cue(CueKind.Say, id, Line: Lines.Key(id, "lifted")));
            return null;
        }

        if (world.Things.FirstOrDefault(t => t.Id == id && t.Kind is Kind.Rock or Kind.Stones or Kind.Fish && t.Id == id) is { HeldBy.Length: 0 } thing)
        {
            (thing.HeldBy, thing.HeldAt) = (god, Globe.Places[thing.Place]);
            return null;
        }

        if (world.Sheep.FirstOrDefault(s => s.Id == id) is { HeldBy.Length: 0 } sheep)
        {
            (sheep.HeldBy, sheep.HeldAt, sheep.To, sheep.Step) = (god, Globe.Places[sheep.Place], -1, 0);
            return null;
        }

        if (world.Clouds.FirstOrDefault(c => c.Id == id) is { HeldBy.Length: 0 } cloud)
        {
            cloud.HeldBy = god;
            return null;
        }

        return "That can't be lifted";
    }

    /// <summary>Moves what a god holds.</summary>
    public static void Move(World world, string god, Vector3 at)
    {
        at = Vector3.Normalize(at);

        foreach (var person in world.People.Where(p => p.HeldBy == god))
        {
            person.HeldAt = at;
        }

        foreach (var thing in world.Things.Where(t => t.HeldBy == god))
        {
            thing.HeldAt = at;
        }

        foreach (var sheep in world.Sheep.Where(s => s.HeldBy == god))
        {
            sheep.HeldAt = at;
        }

        foreach (var cloud in world.Clouds.Where(c => c.HeldBy == god))
        {
            cloud.At = at;
        }
    }

    /// <summary>Puts down what a god holds, on land that is free. Whoever falls into the sea comes ashore wet.</summary>
    public static void LetGo(World world, string god)
    {
        foreach (var person in world.People.Where(p => p.HeldBy == god))
        {
            var from = Globe.Places[person.Place];
            var isSea = !world.Land.IsLand(Globe.Nearest(person.HeldAt));
            var far = Globe.Apart(from, person.HeldAt);
            person.Place = Globe.Nearest(person.HeldAt, p => world.Land.Home.Contains(p) && world.IsFree(p));
            person.HeldBy = "";
            Fall(world, person);

            if (isSea)
            {
                person.WetUntil = world.Time + 30;
                world.Cues.Enqueue(new Cue(CueKind.Splash, person.Id, At: person.HeldAt, God: god));
            }

            var isKind = person.Id is Cast.Kip or Cast.Juno or Cast.Sorrel or Cast.Fenna;
            Life.Trust(person, god, isKind && !isSea ? 7 : -3);
            Life.Remember(world, person, new Memory(world.Day, isSea ? $"{Life.Capital(world.NameOf(god))} dropped me into the sea" : $"{Life.Capital(world.NameOf(god))} picked me up and I flew", god, 4));

            if (far > 0.12f || isSea)
            {
                world.Tell(Sign.Flight, god, isSea ? $"{Life.Capital(world.NameOf(god))} dropped {person.Who.Name} into the sea" : $"{Life.Capital(world.NameOf(god))} carried {person.Who.Name} through the air", 4, person.Id);
            }

            Prayers.Answer(world, god, Need.Company, person.HeldAt);
        }

        foreach (var thing in world.Things.Where(t => t.HeldBy == god).ToList())
        {
            var from = thing.Place;
            thing.HeldBy = "";

            if (!world.Land.IsLand(Globe.Nearest(thing.HeldAt)))
            {
                world.Things.Remove(thing);
                world.Cues.Enqueue(new Cue(CueKind.Splash, At: thing.HeldAt, God: god));
            }
            else
            {
                thing.Place = -1;
                thing.Place = Globe.Nearest(thing.HeldAt, world.IsFree);
                world.Cues.Enqueue(new Cue(CueKind.Rise, At: Globe.Places[thing.Place], God: god));
            }

            if (thing.Place != from || !world.Things.Contains(thing))
            {
                Witness(world, thing.HeldAt, $"{Life.Capital(world.NameOf(god))} moved a rock with nothing but air", god, 3, 0.3f);

                if (thing.Kind != Kind.Fish)
                {
                    Prayers.Answer(world, god, Need.MoveRock, thing.HeldAt);
                }
            }
        }

        foreach (var sheep in world.Sheep.Where(s => s.HeldBy == god))
        {
            sheep.Place = Globe.Nearest(sheep.HeldAt, p => world.Land.Home.Contains(p) && world.IsFree(p));
            sheep.HeldBy = "";
            sheep.Until = world.Time + 6;
            Witness(world, sheep.HeldAt, "A sheep came down from the sky", god, 3, 0.25f);

            if (!world.Story.Any(h => h.Sign == Sign.Sheep && h.Day == world.Day))
            {
                world.Tell(Sign.Sheep, god, $"{Life.Capital(world.NameOf(god))} made a sheep fly", 4, 0);
            }
        }

        foreach (var cloud in world.Clouds.Where(c => c.HeldBy == god))
        {
            cloud.HeldBy = "";
            Prayers.Answer(world, god, Need.MoveCloud, cloud.At);

            if (cloud.Rain > 0)
            {
                Prayers.Answer(world, god, Need.Rain, cloud.At);
            }
        }
    }

    /// <summary>Where somebody is, also between two places.</summary>
    public static Vector3 PlaceOf(Person person)
    {
        if (person.HeldBy.Length > 0)
        {
            return person.HeldAt;
        }

        var here = Globe.Places[person.Place];
        return person.IsMoving ? Vector3.Normalize(Vector3.Lerp(here, Globe.Places[person.Way[0]], person.Step)) : here;
    }

    private static void Fall(World world, Person person)
    {
        person.Way = [];
        person.Step = 0;
        (person.Doing, person.Next, person.With, person.IsOnVow, person.Until) = (Doing.Tumble, Doing.Idle, 0, false, world.Time + 3);
    }

    /// <summary>Everybody who is awake and near enough remembers it.</summary>
    private static void Witness(World world, Vector3 at, string text, string god, int weight, float near)
    {
        foreach (var person in world.People.Where(p => p.Doing != Doing.Sleep && Globe.Apart(PlaceOf(p), at) < near))
        {
            Life.Remember(world, person, new Memory(world.Day, text, god, weight));
            Life.Trust(person, god, 2);
        }
    }
}
