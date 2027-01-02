/// <summary>Who looks up and asks for something, and what counts as an answer.</summary>
public static class Prayers
{
    private const double Patience = 80;
    private const double Pause = 24;
    private const float RightThere = 0.45f;

    /// <summary>Every world begins with the same request, for rain, because hanging up one rain cloud answers it.</summary>
    public static void Begin(World world)
    {
        world.PrayerAfter = 0;
        Ask(world, Lines.Asks[0]);
    }

    public static void Step(World world, bool isWatched)
    {
        if (world.Prayer is { } prayer)
        {
            var person = world.Find(prayer.Who);

            if (person.HeldBy.Length > 0 || person.Doing == Doing.Tumble)
            {
                return;
            }

            if (!isWatched || world.Time > prayer.Since + Patience)
            {
                Close(world);

                if (isWatched && prayer.Need != Need.Welcome)
                {
                    Life.Remember(world, person, new Memory(world.Day, "I asked the sky for something and nobody answered", "", 1));
                }
            }
            else if (!person.IsMoving && person.Doing != Doing.Pray)
            {
                Kneel(world, person);
            }

            return;
        }

        if (isWatched && world.Time > world.PrayerAfter && world.Time > world.FeastUntil && Choose(world) is { } ask)
        {
            Ask(world, ask);
        }
    }

    /// <summary>The dry field that needs rain most, as a place, or -1.</summary>
    public static int DryField(World world) => world.Things.Where(t => t.Kind == Kind.Field && t.Water < 0.12f && t.Size < 1).Select(t => t.Place).DefaultIfEmpty(-1).First();

    /// <summary>Closes the prayer if this act was what it asked for.</summary>
    public static void Answer(World world, string god, Need need, Vector3 at)
    {
        if (world.Prayer is not { } prayer || prayer.Need != need || (prayer.Target >= 0 && Globe.Apart(Globe.Places[prayer.Target], at) > RightThere))
        {
            return;
        }

        var person = world.Find(prayer.Who);
        Life.Trust(person, god, 14);
        person.Mood = Math.Min(1, person.Mood + 0.4f);
        var what = need switch
        {
            Need.Rain => "I asked for rain and it rained",
            Need.Tree => "I asked for a tree and one came up",
            Need.Star => "I asked for a star and it was lit for me",
            Need.Fish => "I asked for a fish and it fell from the sky",
            Need.MoveRock => "I asked, and the rock moved",
            _ => "I asked for something and it happened",
        };
        Life.Remember(world, person, new Memory(world.Day, what, god, 4));
        world.Tell(need switch { Need.Rain => Sign.Rain, Need.Tree => Sign.Tree, Need.Star => Sign.Star, Need.Fish => Sign.Fish, Need.MoveRock => Sign.Rock, _ => Sign.Word }, god, $"{person.Who.Name} asked for {need switch { Need.Rain => "rain", Need.Tree => "a tree", Need.Star => "a star", Need.Fish => "a fish", Need.MoveRock => "a rock to move", _ => "a cloud to go away" }} and got it from {world.NameOf(god)}", 4, person.Id);
        world.Cues.Enqueue(new Cue(CueKind.Answered, person.Id, At: Acts.PlaceOf(person), God: god));
        world.Cues.Enqueue(new Cue(CueKind.Say, person.Id, Line: Lines.Key(person.Id, "thanks")));
        Close(world);
        person.Doing = Doing.Dance;
        person.Until = world.Time + 6;
    }

    /// <summary>Somebody up there has said something, so the asking is over.</summary>
    public static void Close(World world)
    {
        if (world.Prayer is not { } prayer)
        {
            return;
        }

        world.Prayer = null;
        world.PrayerAfter = world.Time + Pause + world.Roll() * 14;
        var person = world.Find(prayer.Who);

        if (person.Doing == Doing.Pray)
        {
            person.Doing = Doing.Idle;
            person.Until = world.Time + 1;
        }
    }

    private static Lines.Ask? Choose(World world)
    {
        var able = Lines.Asks.Where(a => world.Find(a.Who) is { HeldBy.Length: 0, Doing: not (Doing.Sleep or Doing.Tumble), IsOnVow: false } && !world.Prayed.Contains(a.Who) && (a.When?.Invoke(world) ?? true)).ToList();

        if (able.Count == 0)
        {
            return null;
        }

        var fresh = able.Where(a => !world.Said.Contains(Lines.Key(a.Who, a.Topic))).ToList();
        return world.Pick(fresh.Count > 0 ? fresh : able);
    }

    private static void Ask(World world, Lines.Ask ask)
    {
        var person = world.Find(ask.Who);
        world.Prayer = new Prayer { Id = world.NewId(), Who = ask.Who, Need = ask.Need, Line = Lines.Key(ask.Who, ask.Topic), Since = world.Time, Target = ask.Need == Need.Rain ? DryField(world) : -1 };
        world.Prayed.Add(ask.Who);

        if (world.Prayed.Count > 4)
        {
            world.Prayed.RemoveAt(0);
        }

        person.Way = person.IsMoving && person.Step > 0 ? [person.Way[0]] : [];
        person.IsOnVow = false;
        (person.Next, person.With, person.Carry) = (Doing.Pray, 0, Carry.None);

        if (!person.IsMoving)
        {
            Kneel(world, person);
        }
    }

    private static void Kneel(World world, Person person)
    {
        person.Doing = Doing.Pray;
        person.Until = world.Time + Patience + 5;
    }
}
