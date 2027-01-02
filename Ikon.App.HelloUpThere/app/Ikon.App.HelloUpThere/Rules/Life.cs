/// <summary>How the world goes on by itself. No AI and no clock: the caller says how much time passes.</summary>
public static class Life
{
    private const float Pace = 0.62f;
    private const float Stroll = 0.42f;
    private const float RainReach = 0.24f;
    private const int MostTrees = 60;
    private const int FewestTrees = 18;

    /// <param name="isWatched">Whether somebody is looking. People pray only then.</param>
    public static void Step(World world, double seconds, bool isWatched)
    {
        var day = world.Day;
        world.Time += seconds;
        var dt = (float)seconds;
        Weather(world, dt);
        Grow(world, dt);
        Graze(world, dt);

        foreach (var person in world.People)
        {
            Live(world, person, dt);
        }

        Feasts(world);
        Prayers.Step(world, isWatched);

        if (world.Day != day)
        {
            Seasons(world);
        }
    }

    private static void Weather(World world, float dt)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.011f * dt);

        foreach (var cloud in world.Clouds.Where(c => c.HeldBy.Length == 0))
        {
            if (cloud.Rain > 0)
            {
                cloud.Rain = Math.Max(0, cloud.Rain - dt);
                Soak(world, cloud, dt);
            }

            // A cloud that a god hung up stays where it was hung until it is empty
            if (cloud.God.Length == 0 || cloud.Rain <= 0)
            {
                cloud.At = Vector3.Normalize(Vector3.Transform(cloud.At, turn));
            }
        }

        world.Clouds.RemoveAll(c => c.God.Length > 0 && c.Rain <= 0 && c.HeldBy.Length == 0);

        if (world.Time > world.RainAfter && world.Clouds.Where(c => c.God.Length == 0 && c.Rain <= 0).ToList() is { Count: > 0 } fair)
        {
            world.Pick(fair).Rain = 26;
            world.RainAfter = world.Time + 130 + world.Roll() * 160;
        }
    }

    private static void Soak(World world, Cloud cloud, float dt)
    {
        foreach (var thing in world.Things.Where(t => t.HeldBy.Length == 0 && Globe.Apart(Globe.Places[t.Place], cloud.At) < RainReach))
        {
            if (thing.Kind == Kind.Field)
            {
                thing.Water = Math.Min(1, thing.Water + dt * 0.09f);
            }
            else if (thing.Kind is Kind.Tree or Kind.Bush or Kind.Flowers)
            {
                thing.Size = Math.Min(1, thing.Size + dt * 0.012f);
            }
        }

        foreach (var person in world.People.Where(p => p.HeldBy.Length == 0 && p.Doing is not (Doing.Sleep or Doing.Shelter) && Globe.Apart(Globe.Places[p.Place], cloud.At) < RainReach))
        {
            if (person.WetUntil < world.Time && cloud.God.Length > 0)
            {
                Remember(world, person, new Memory(world.Day, $"{Capital(world.NameOf(cloud.God))} rained on me", cloud.God, 2));
            }

            person.WetUntil = world.Time + 14;

            if (world.Roll() < dt * 0.012 && person.ColdUntil < world.Time)
            {
                person.ColdUntil = world.Time + World.DayLength * 0.7;
                Remember(world, person, new Memory(world.Day, "I caught a cold in the rain", cloud.God, 2));
            }
        }
    }

    private static void Grow(World world, float dt)
    {
        foreach (var thing in world.Things)
        {
            switch (thing.Kind)
            {
                case Kind.Tree:
                    thing.Size = Math.Min(1, thing.Size + dt * 0.0022f);
                    break;
                case Kind.Bush:
                    thing.Size = Math.Min(1, thing.Size + dt * 0.0055f);
                    break;
                case Kind.Flowers:
                    thing.Size = Math.Min(1, thing.Size + dt * 0.01f);
                    break;
                case Kind.Field when thing.Water > 0:
                    thing.Water = Math.Max(0, thing.Water - dt * 0.0035f);
                    thing.Size = Math.Min(1, thing.Size + dt * 0.0052f);
                    break;
            }
        }
    }

    private static void Graze(World world, float dt)
    {
        foreach (var sheep in world.Sheep.Where(s => s.HeldBy.Length == 0))
        {
            if (sheep.To >= 0)
            {
                sheep.Step += dt * 0.28f;

                if (sheep.Step >= 1)
                {
                    (sheep.Place, sheep.To, sheep.Step) = (sheep.To, -1, 0);
                    sheep.Until = world.Time + 4 + world.Roll() * 12;
                }
            }
            else if (world.Time > sheep.Until && !world.IsDark(sheep.Place))
            {
                var beside = Globe.Beside[sheep.Place].Where(world.IsFree).ToList();

                if (beside.Count > 0)
                {
                    sheep.To = world.Pick(beside);
                }

                sheep.Until = world.Time + 5;
            }
        }
    }

    private static void Live(World world, Person person, float dt)
    {
        if (person.HeldBy.Length > 0)
        {
            return;
        }

        person.Hunger = Math.Min(1, person.Hunger + dt / 260);
        person.Lonely = Math.Clamp(person.Lonely + dt / (person.Doing == Doing.Chat ? -20 : 300), 0, 1);
        var ease = person.Hunger > 0.95f ? -0.5f : person.ColdUntil > world.Time ? -0.15f : 0.2f;
        person.Mood += (ease - person.Mood) * dt / 90;

        if (person.IsMoving)
        {
            Walk(world, person, dt);
            return;
        }

        if (world.Time < person.Until)
        {
            return;
        }

        Finish(world, person);
        Decide(world, person);
    }

    private static void Walk(World world, Person person, float dt)
    {
        var isPlaying = person.Next == Doing.Play || person.Who.IsChild;
        person.Step += dt * (isPlaying ? Pace * 1.25f : person.Who.Age > 70 ? Stroll : Pace);

        if (person.Step < 1)
        {
            return;
        }

        person.Place = person.Way[0];
        person.Way.RemoveAt(0);
        person.Step = person.IsMoving ? person.Step - 1 : 0;

        // The other one walks too, so the way to them is found again at every place
        if (person.With > 0 && person.Next is (Doing.Give or Doing.Chat or Doing.Tell))
        {
            var other = world.Find(person.With);

            if (Globe.Beside[person.Place].Contains(other.Place) || other.Place == person.Place)
            {
                person.Way.Clear();
                person.Step = 0;
            }
            else
            {
                Send(world, person, other.Place, person.Next, person.With);
            }
        }

        if (!person.IsMoving)
        {
            Arrive(world, person);
        }
    }

    /// <summary>Starts what a person came for.</summary>
    private static void Arrive(World world, Person person)
    {
        person.Doing = person.Next;
        person.Until = world.Time + person.Next switch
        {
            Doing.Sleep => 12,
            Doing.Eat => 6,
            Doing.Chat or Doing.Tell => 8,
            Doing.Give => 4,
            Doing.Build => 9,
            Doing.Chop or Doing.Farm => 8,
            Doing.Fish => 11,
            Doing.Plant or Doing.Stack or Doing.Pick => 6,
            Doing.Gaze or Doing.Rest or Doing.Guard => 13,
            Doing.Dance or Doing.Sing => 10,
            _ => 5,
        };

        if (person.Doing == Doing.Chat && person.With > 0)
        {
            var other = world.Find(person.With);

            if (other.HeldBy.Length > 0 || other.Doing is Doing.Sleep or Doing.Pray or Doing.Held || Genesis.Far(person.Place, other.Place) > 0.3f)
            {
                person.Until = world.Time + 1;
                person.Doing = Doing.Idle;
                return;
            }

            other.Way.Clear();
            other.Step = 0;
            (other.Doing, other.Next, other.With, other.Until) = (Doing.Chat, Doing.Chat, person.Id, person.Until);
            world.Cues.Enqueue(new Cue(CueKind.Chat, person.Id, other.Id));
        }
    }

    /// <summary>What a finished doing brings.</summary>
    private static void Finish(World world, Person person)
    {
        var doing = person.Doing;
        person.Doing = Doing.Idle;
        var here = Globe.Beside[person.Place].Append(person.Place).Select(world.At).OfType<Thing>().ToList();

        switch (doing)
        {
            case Doing.Eat when world.Food > 0:
                world.Food--;
                person.Hunger = 0;
                person.Mood = Math.Min(1, person.Mood + 0.2f);
                break;

            case Doing.Pick when here.FirstOrDefault(t => t.Kind == Kind.Bush && t.Size > 0.6f) is { } bush:
                bush.Size = 0.15f;
                world.Food += 2;
                break;

            case Doing.Farm when here.FirstOrDefault(t => t.Kind == Kind.Field) is { } field:
                if (field.Size >= 1)
                {
                    field.Size = 0;
                    world.Food += 9;
                    world.Cues.Enqueue(new Cue(CueKind.Harvest, person.Id, At: Globe.Places[field.Place]));
                    world.Tell(Sign.Tree, "", $"{person.Who.Name} brought in the harvest", 2, person.Id);
                }
                else
                {
                    // A bucket from the sea is a poor rain, but it keeps the field alive
                    field.Water = Math.Min(1, field.Water + 0.1f);
                }

                break;

            case Doing.Fish when world.Roll() < 0.6:
                world.Food += 2;
                break;

            case Doing.Chop when here.FirstOrDefault(t => t.Kind == Kind.Tree && t.Size > 0.85f) is { } tree:
                world.Things.Remove(tree);
                world.Wood += 4;
                break;

            case Doing.Build:
                Works.Build(world, person);
                break;

            case Doing.Chat when person.With > 0 && person.Id < person.With:
                Talks.End(world, person, world.Find(person.With));
                break;
        }

        Vows.Finish(world, person, doing);
        person.With = 0;
        person.Carry = Carry.None;
    }

    private static void Decide(World world, Person person)
    {
        if (world.Time < world.FeastUntil)
        {
            JoinFeast(world, person);
            return;
        }

        // Supper, or they would be starving by the morning
        if (world.IsDark(person.Place) && person.Hunger > 0.4f && world.Food > 0)
        {
            Send(world, person, Beside(world, world.Land.Village, person), Doing.Eat);
            return;
        }

        if (world.IsDark(person.Place) && GoesToBed(world, person))
        {
            Send(world, person, HomeOf(world, person), Doing.Sleep);
            return;
        }

        if (person.WetUntil > world.Time && person.Id is (Cast.Tilo or Cast.Fenna or Cast.Mab) && world.Clouds.Any(c => c.Rain > 0 && Globe.Apart(c.At, Globe.Places[person.Place]) < RainReach))
        {
            Send(world, person, HomeOf(world, person), Doing.Shelter);
            return;
        }

        if (Vows.Start(world, person))
        {
            return;
        }

        if (person.Hunger > 0.75f && world.Food > 0)
        {
            Send(world, person, Beside(world, world.Land.Village, person), Doing.Eat);
            return;
        }

        // A shrine is everybody's work, and people are in a hurry with it
        if (!person.Who.IsChild && world.Roll() < 0.3 && Works.Site(world) is { Kind: Kind.Shrine })
        {
            Do(world, person, Doing.Build);
            return;
        }

        var wish = world.Roll();

        if (wish < 0.24 + person.Lonely * 0.4)
        {
            var other = person.Likes.Where(l => l.Value > -25 && world.Find(l.Key) is { HeldBy.Length: 0, Doing: not (Doing.Sleep or Doing.Pray or Doing.Chat) }).Select(l => (l.Key, Near: l.Value / 60.0 - Genesis.Far(person.Place, world.Find(l.Key).Place) * 2 + world.Roll())).OrderByDescending(l => l.Near).FirstOrDefault().Key;

            if (other > 0)
            {
                Send(world, person, world.Find(other).Place, Doing.Chat, other);
                return;
            }
        }

        var work = person.LazyUntil > world.Time ? world.Pick([Doing.Rest, Doing.Gaze, Doing.Play])
            : world.Food < 12 && !person.Who.IsChild ? world.Pick([Doing.Pick, Doing.Fish, Doing.Farm])
            : wish > 0.93 ? world.Pick([Doing.Rest, Doing.Gaze, Doing.Pick])
            : person.Who.Work[Math.Min(2, (int)(world.Roll() * world.Roll() * 3.6))];
        Do(world, person, work);
    }

    /// <summary>Sends somebody to where a thing can be done. When it can't be done anywhere, they rest.</summary>
    public static void Do(World world, Person person, Doing doing)
    {
        int? place = doing switch
        {
            Doing.Pick when world.Food < 60 => Closest(world, person, t => t.Kind == Kind.Bush && t.Size > 0.6f),
            Doing.Farm => Closest(world, person, t => t.Kind == Kind.Field && (t.Size >= 1 || t.Water < 0.9f)),
            Doing.Chop when world.Wood < 30 && world.Things.Count(t => t.Kind == Kind.Tree) > FewestTrees => Closest(world, person, t => t.Kind == Kind.Tree && t.Size > 0.85f && world.Land.Home.Contains(t.Place)),
            Doing.Build => Works.Site(world) is { } site ? Beside(world, site.Place, person) : null,
            Doing.Fish when world.Food < 60 => world.Land.Home.Where(world.Land.IsShore).Where(world.IsFree).OrderBy(p => Genesis.Far(p, person.Place) + world.Roll() * 0.25).Select(p => (int?)p).FirstOrDefault(),
            Doing.Gaze or Doing.Rest or Doing.Sing or Doing.Play or Doing.Dance => Around(world, person.Place, doing == Doing.Play ? 4 : 2),
            _ => null,
        };

        if (place is not { } there)
        {
            Send(world, person, Around(world, person.Place, 2), Doing.Rest);
            return;
        }

        Send(world, person, there, doing);
    }

    public static void Send(World world, Person person, int place, Doing next, int with = 0)
    {
        person.Next = next;
        person.With = with;

        if (person.Place == place)
        {
            person.Way = [];
            Arrive(world, person);
            return;
        }

        // From the middle of a step the way goes on from the place ahead, or the person would jump
        if (person.IsMoving && person.Step > 0)
        {
            var ahead = person.Way[0];
            person.Way = [ahead, .. world.Land.Way(ahead, place) ?? []];
        }
        else
        {
            person.Way = world.Land.Way(person.Place, place) ?? [];
        }

        person.Doing = Doing.Idle;

        if (!person.IsMoving)
        {
            // No way over land leads there
            (person.Next, person.With, person.Until) = (Doing.Idle, 0, world.Time + 3);
        }
    }

    public static int Around(World world, int place, int steps)
    {
        for (var i = 0; i < steps; i++)
        {
            var beside = Globe.Beside[place].Where(world.IsFree).ToList();
            place = beside.Count > 0 ? world.Pick(beside) : place;
        }

        return place;
    }

    /// <summary>A free place beside a thing, on the side of the person who comes.</summary>
    public static int Beside(World world, int place, Person person)
    {
        var taken = world.People.Where(p => p != person).Select(p => p.IsMoving ? p.Way[^1] : p.Place).ToHashSet();
        return Globe.Beside[place].Where(world.IsFree).OrderBy(p => (taken.Contains(p) ? 1 : 0) + Genesis.Far(p, person.Place)).FirstOrDefault(place);
    }

    public static void Remember(World world, Person person, Memory memory)
    {
        if (person.Memories.Any(m => m.Text == memory.Text && m.Day == memory.Day))
        {
            return;
        }

        person.Memories.Add(memory);

        if (person.Memories.Count > World.MostMemories)
        {
            // What was light is forgotten first, and of the equally light the oldest
            person.Memories.Remove(person.Memories.MinBy(m => m.Weight * 3 + m.Day)!);
        }
    }

    public static void Like(Person person, int other, int more)
    {
        if (person.Id != other)
        {
            person.Likes[other] = Math.Clamp(person.Likes.GetValueOrDefault(other) + more, -100, 100);
        }
    }

    public static void Trust(Person person, string god, int more)
    {
        if (god.Length > 0)
        {
            person.Trust[god] = Math.Clamp(person.Trust.GetValueOrDefault(god) + more, -100, 100);
        }
    }

    public static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static int? Closest(World world, Person person, Func<Thing, bool> which)
    {
        var thing = world.Things.Where(t => t.HeldBy.Length == 0 && which(t) && world.Land.Home.Contains(t.Place)).OrderBy(t => Genesis.Far(t.Place, person.Place) + world.Roll() * 0.2).FirstOrDefault();
        return thing == null ? null : Beside(world, thing.Place, person);
    }

    // Somebody is always up a little longer, so that the nights are not empty
    private static bool GoesToBed(World world, Person person) => person.Who.IsChild || (person.Id * 7 + world.Day * 5) % 12 >= 4 || world.Hour is > 23 or < 5;

    private static int HomeOf(World world, Person person)
    {
        var hut = world.Things.FirstOrDefault(t => t.Kind == Kind.Hut && t.Look == person.Who.House && t.Size >= 1);
        return hut == null ? Beside(world, world.Land.Village, person) : Beside(world, hut.Place, person);
    }

    private static void JoinFeast(World world, Person person)
    {
        var fire = world.Land.Village;

        if (Genesis.Far(person.Place, fire) < 0.24f)
        {
            person.Doing = Doing.Dance;
            person.Until = Math.Min(world.FeastUntil, world.Time + 6);
            person.Mood = Math.Min(1, person.Mood + 0.15f);
            return;
        }

        Send(world, person, Beside(world, fire, person), Doing.Dance);
    }

    private static void Feasts(World world)
    {
        // Every third day in the evening one of the days that people remember comes round again
        if (world.Hour is > 17.2 and < 17.6 && world.FeastUntil < world.Time && world.Beliefs.Count > 0 && world.Day > world.Beliefs[^1].Day && world.Day % 3 == world.Beliefs[^1].Day % 3)
        {
            Celebrate(world, world.Beliefs.Count - 1);
        }
    }

    public static void Celebrate(World world, int belief)
    {
        world.FeastOf = belief;
        world.FeastUntil = world.Time + 42;
        world.Tell(world.Beliefs[belief].Sign, world.Beliefs[belief].God, $"Everybody celebrated {world.Beliefs[belief].Name}", 3, 0);
        world.Cues.Enqueue(new Cue(CueKind.Feast, At: Globe.Places[world.Land.Village]));

        foreach (var person in world.People.Where(p => p.HeldBy.Length == 0 && p.Doing != Doing.Pray))
        {
            person.Way = person.IsMoving ? [person.Way[0]] : [];
            person.Until = 0;
            person.With = 0;
        }
    }

    /// <summary>Once a day: the woods spread, and what floats in the sea or lies about is tidied up.</summary>
    private static void Seasons(World world)
    {
        world.Things.RemoveAll(t => t.Kind == Kind.Fish);

        foreach (var tree in world.Things.Where(t => t.Kind == Kind.Tree && t.Size >= 1).ToList())
        {
            if (world.Things.Count(t => t.Kind == Kind.Tree) < MostTrees && world.Roll() < 0.08 && Globe.Beside[tree.Place].Where(world.IsFree).ToList() is { Count: > 0 } beside)
            {
                Genesis.Put(world, Kind.Tree, world.Pick(beside), 0.05f, tree.Look);
            }
        }

        Works.Plan(world);
    }
}
