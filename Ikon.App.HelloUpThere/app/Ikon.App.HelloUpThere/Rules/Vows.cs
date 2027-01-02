/// <summary>What people do because the sky spoke. The AI only chooses one of these; what it does to the world is decided here.</summary>
public static class Vows
{
    private const double Between = 16;
    private const float Near = 0.3f;

    /// <summary>What a person can be told to do to another person.</summary>
    public static bool NeedsSomebody(Deed deed) => deed is Deed.BringFood or Deed.Apologize or Deed.Befriend or Deed.Follow or Deed.Avoid;

    /// <summary>How many times they do it, by how they took it.</summary>
    public static int Times(Deed deed, Take take)
    {
        var times = take switch
        {
            Take.NotAtAll => 0,
            Take.Doubtfully or Take.Grudgingly => 1,
            Take.Misheard => 2,
            Take.TooSeriously => 6,
            Take.Literally => 4,
            _ => 3,
        };
        return deed switch
        {
            Deed.Nothing => 0,
            Deed.StopWorking => Math.Min(1, times),
            Deed.TellEverybody or Deed.Follow or Deed.BuildTower => times * 2,
            _ => times,
        };
    }

    /// <summary>Takes up what the sky said. Returns false when there is nothing to do about it.</summary>
    public static bool Make(World world, Person person, Deed deed, int whom, Take take, string god, string because)
    {
        var times = Times(deed, take);

        if (whom == person.Id || whom < 1 || whom > world.People.Count)
        {
            whom = 0;
        }

        if (NeedsSomebody(deed) && whom == 0)
        {
            whom = person.Who.Ties.Keys.FirstOrDefault();
        }

        if (times == 0)
        {
            return false;
        }

        person.Vow = new Vow(deed, whom, times, 0, take, god, because, world.Time);
        person.IsOnVow = false;

        // What they were doing can wait
        person.Way = person.IsMoving && person.Step > 0 ? [person.Way[0]] : [];
        (person.Next, person.With, person.Until) = (Doing.Idle, 0, 0);
        return true;
    }

    /// <summary>Goes on with the vow if it is time for it.</summary>
    public static bool Start(World world, Person person)
    {
        person.IsOnVow = false;

        if (person.Vow is not { Left: > 0 } vow || world.Time < vow.NextAt)
        {
            return false;
        }

        var here = person.Place;
        var other = vow.Whom > 0 ? world.Find(vow.Whom) : null;

        // Nobody is woken up for it
        if (NeedsSomebody(vow.Deed) && other is not { HeldBy.Length: 0, Doing: not Doing.Sleep })
        {
            person.Vow = vow with { NextAt = world.Time + 10 };
            return false;
        }

        switch (vow.Deed)
        {
            case Deed.BringFood:
                Life.Send(world, person, other!.Place, Doing.Give, vow.Whom);
                person.Carry = Carry.Basket;
                break;
            case Deed.Apologize or Deed.Befriend:
                Life.Send(world, person, other!.Place, Doing.Chat, vow.Whom);
                break;
            case Deed.Follow:
                Life.Send(world, person, Life.Beside(world, other!.Place, person), Doing.Gaze);
                break;
            case Deed.Avoid:
                Life.Send(world, person, Farthest(world, other!.Place), Doing.Rest);
                break;
            case Deed.PlantTrees or Deed.PlantFlowers:
                Life.Send(world, person, Life.Around(world, here, 3), Doing.Plant);
                person.Carry = Carry.Seedling;
                break;
            case Deed.StackStones or Deed.BuildTower or Deed.BuildBench:
                Life.Send(world, person, Life.Beside(world, SiteOf(world, person, vow).Place, person), vow.Deed == Deed.StackStones ? Doing.Stack : Doing.Build);
                person.Carry = vow.Deed == Deed.BuildBench ? Carry.Wood : Carry.Stone;
                break;
            case Deed.GatherFood:
                Life.Do(world, person, Doing.Pick);
                break;
            case Deed.GoFishing:
                Life.Do(world, person, Doing.Fish);
                break;
            case Deed.ChopWood:
                Life.Do(world, person, Doing.Chop);
                break;
            case Deed.Dance:
                Life.Send(world, person, Life.Beside(world, world.Land.Village, person), Doing.Dance);
                break;
            case Deed.Sing:
                Life.Send(world, person, Life.Beside(world, world.Land.Village, person), Doing.Sing);
                break;
            case Deed.SitStill:
                Life.Send(world, person, here, Doing.Rest);
                break;
            case Deed.WalkAround:
                Life.Send(world, person, Farthest(world, here), Doing.Idle);
                break;
            case Deed.WatchStars:
                Life.Send(world, person, world.Land.Home.Where(world.IsFree).MaxBy(p => world.Land.Height(Globe.Places[p])), Doing.Gaze);
                break;
            case Deed.GuardIt:
                var guarded = world.Things.Where(t => t.Kind is Kind.Rock or Kind.Shrine or Kind.Field && world.Land.Home.Contains(t.Place)).MinBy(t => Genesis.Far(t.Place, here));
                Life.Send(world, person, guarded == null ? here : Life.Beside(world, guarded.Place, person), Doing.Guard);
                break;
            case Deed.TellEverybody:
                var next = world.People.Where(p => p != person && p.Doing != Doing.Sleep && p.HeldBy.Length == 0 && !p.Memories.Any(m => m.IsHearsay && m.About == person.Id && m.Day == world.Day)).MinBy(p => Genesis.Far(p.Place, here));

                if (next == null)
                {
                    person.Vow = null;
                    return false;
                }

                Life.Send(world, person, next.Place, Doing.Tell, next.Id);
                break;
            case Deed.StopWorking:
                person.LazyUntil = world.Time + World.DayLength;
                Life.Send(world, person, here, Doing.Rest);
                break;
            default:
                person.Vow = null;
                return false;
        }

        person.IsOnVow = true;
        return true;
    }

    /// <summary>Writes down what one round of the vow did.</summary>
    public static void Finish(World world, Person person, Doing doing)
    {
        if (!person.IsOnVow || person.Vow is not { } vow)
        {
            return;
        }

        person.IsOnVow = false;

        // Whoever was to get the food has walked on, so it doesn't count and they are looked for again
        if (vow.Deed == Deed.BringFood && (doing != Doing.Give || Genesis.Far(person.Place, world.Find(vow.Whom).Place) >= Near))
        {
            person.Vow = vow with { NextAt = world.Time + 2 };
            return;
        }

        var done = vow.Done + 1;
        person.Vow = vow.Left > 1 ? vow with { Left = vow.Left - 1, Done = done, NextAt = world.Time + Between + world.Roll() * 14 } : null;
        var name = person.Who.Name;

        switch (vow.Deed)
        {
            case Deed.BringFood:
                var fed = world.Find(vow.Whom);
                world.Food = Math.Max(0, world.Food - 1);
                fed.Hunger = Math.Max(0, fed.Hunger - 0.5f);
                Life.Like(fed, person.Id, 9);
                Life.Like(person, fed.Id, 8);
                fed.Mood = Math.Min(1, fed.Mood + 0.25f);
                fed.Memories.RemoveAll(m => m.About == person.Id && m.Text.StartsWith($"{name} brought me food", StringComparison.Ordinal));
                Life.Remember(world, fed, new Memory(world.Day, $"{name} brought me food{Often(done)}", vow.God, 3, person.Id));
                Note(world, person, vow, Sign.Word, $"{name} brought {fed.Who.Name} food{Often(done)}");
                break;

            case Deed.Apologize or Deed.Befriend when doing == Doing.Chat:
                var other = world.Find(vow.Whom);
                Life.Like(other, person.Id, vow.Deed == Deed.Apologize ? 16 : 8);
                Life.Like(person, other.Id, vow.Deed == Deed.Apologize ? 12 : 8);
                Life.Remember(world, other, new Memory(world.Day, vow.Deed == Deed.Apologize ? $"{name} said sorry to me" : $"{name} came just to talk", vow.God, 3, person.Id));
                Note(world, person, vow, Sign.Word, vow.Deed == Deed.Apologize ? $"{name} said sorry to {other.Who.Name}" : $"{name} went to make friends with {other.Who.Name}");
                break;

            case Deed.Follow:
                var followed = world.Find(vow.Whom);
                Life.Like(followed, person.Id, done > 2 ? -3 : 1);
                Life.Remember(world, followed, new Memory(world.Day, $"{name} follows me everywhere", vow.God, 3, person.Id));
                Note(world, person, vow, Sign.Word, $"{name} followed {followed.Who.Name} everywhere");
                break;

            case Deed.Avoid:
                Life.Like(world.Find(vow.Whom), person.Id, -4);
                Note(world, person, vow, Sign.Word, $"{name} kept out of the way of {world.Find(vow.Whom).Who.Name}");
                break;

            case Deed.PlantTrees or Deed.PlantFlowers when world.Things.Count < 190:
                var spot = Globe.Beside[person.Place].Append(person.Place).Where(world.IsFree).DefaultIfEmpty(-1).First();

                if (spot >= 0)
                {
                    var plant = Genesis.Put(world, vow.Deed == Deed.PlantTrees ? Kind.Tree : Kind.Flowers, spot, vow.Deed == Deed.PlantTrees ? 0.1f : 0.3f, (int)(world.Roll() * 4));
                    plant.God = vow.God;
                    world.Cues.Enqueue(new Cue(CueKind.Sprout, person.Id, At: Globe.Places[spot]));
                    Note(world, person, vow, Sign.Tree, vow.Deed == Deed.PlantTrees ? $"{name} planted {(done == 1 ? "a tree" : $"{done} trees")}" : $"{name} planted flowers{Often(done)}");
                }

                break;

            case Deed.StackStones or Deed.BuildTower or Deed.BuildBench:
                var site = SiteOf(world, person, vow);
                site.Size = Math.Min(1, site.Size + (vow.Deed == Deed.BuildBench ? 0.5f : 0.14f));
                world.Cues.Enqueue(new Cue(CueKind.Rise, person.Id, At: Globe.Places[site.Place]));
                Note(world, person, vow, Sign.Rock, vow.Deed switch { Deed.StackStones => $"{name} piled up stones, {done} high", Deed.BuildTower => $"{name} worked on a tower to the sky", _ => $"{name} built a bench" });
                break;

            case Deed.TellEverybody when doing == Doing.Tell && person.With > 0:
                var hearer = world.Find(person.With);
                Life.Remember(world, hearer, new Memory(world.Day, $"{name} told me what {world.NameOf(vow.God)} said: {vow.Because}", vow.God, 2, person.Id, IsHearsay: true));
                hearer.Lonely = Math.Max(0, hearer.Lonely - 0.3f);
                Note(world, person, vow, Sign.Word, $"{name} told {(done == 1 ? "somebody" : $"{done} people")} what {world.NameOf(vow.God)} said");
                break;

            case Deed.Dance or Deed.Sing or Deed.SitStill or Deed.WalkAround or Deed.WatchStars or Deed.GuardIt or Deed.StopWorking:
                person.Mood = Math.Min(1, person.Mood + 0.1f);
                Note(world, person, vow, Sign.Word, vow.Deed switch
                {
                    Deed.Dance => $"{name} danced by the fire{Often(done)}",
                    Deed.Sing => $"{name} sang by the fire{Often(done)}",
                    Deed.SitStill => $"{name} sat perfectly still{Often(done)}",
                    Deed.WalkAround => $"{name} walked across the whole land{Often(done)}",
                    Deed.WatchStars => $"{name} sat on the hill and looked up",
                    Deed.GuardIt => $"{name} stood guard{Often(done)}",
                    _ => $"{name} stopped working for a day",
                });
                break;
        }
    }

    /// <summary>What a person is doing for the vow, for the card and for the AI.</summary>
    public static string Say(Vow vow) => vow.Deed switch
    {
        Deed.BringFood => $"Brings {Cast.Of(vow.Whom).Name} food",
        Deed.Apologize => $"Wants to say sorry to {Cast.Of(vow.Whom).Name}",
        Deed.Befriend => $"Wants to be friends with {Cast.Of(vow.Whom).Name}",
        Deed.Follow => $"Follows {Cast.Of(vow.Whom).Name}",
        Deed.Avoid => $"Keeps away from {Cast.Of(vow.Whom).Name}",
        Deed.PlantTrees => "Plants trees",
        Deed.PlantFlowers => "Plants flowers",
        Deed.StackStones => "Piles up stones",
        Deed.BuildTower => "Builds a tower to the sky",
        Deed.BuildBench => "Builds a bench",
        Deed.GatherFood => "Gathers food",
        Deed.GoFishing => "Goes fishing",
        Deed.ChopWood => "Chops wood",
        Deed.Dance => "Dances",
        Deed.Sing => "Sings",
        Deed.SitStill => "Sits still",
        Deed.WalkAround => "Walks across the land",
        Deed.WatchStars => "Watches the stars",
        Deed.GuardIt => "Stands guard",
        Deed.TellEverybody => "Tells everybody",
        Deed.StopWorking => "Has stopped working",
        _ => "",
    } + (vow.Done > 1 ? $", {vow.Done} times so far" : "");

    private static string Often(int done) => done switch { 1 => "", 2 => ", twice", _ => $", {done} times" };

    /// <summary>One line in the story for one vow, which grows with it.</summary>
    private static void Note(World world, Person person, Vow vow, Sign sign, string text)
    {
        world.Story.RemoveAll(h => h.Who == person.Id && h.God == vow.God && h.Text.Contains(TailOf(vow), StringComparison.Ordinal));
        world.Tell(sign, vow.God, $"{text}{TailOf(vow)}", vow.Take is Take.TooSeriously or Take.Literally or Take.Misheard ? 4 : 3, person.Id);
    }

    private static string TailOf(Vow vow) => vow.Because.Length > 0 ? $", because the sky said \u201c{vow.Because}\u201d" : "";

    private static int Farthest(World world, int from) => world.Land.Home.Where(world.IsFree).MaxBy(p => Genesis.Far(p, from) + (float)world.Roll() * 0.2f);

    private static Thing SiteOf(World world, Person person, Vow vow)
    {
        var kind = vow.Deed switch { Deed.StackStones => Kind.Stones, Deed.BuildTower => Kind.Tower, _ => Kind.Bench };

        if (world.Things.FirstOrDefault(t => t.Kind == kind && t.Owner == person.Id && t.Size < 1) is { } site)
        {
            return site;
        }

        var place = Globe.Nearest(Globe.Places[person.Place], p => world.IsFree(p) && world.Land.Home.Contains(p) && p != person.Place && Genesis.Far(p, world.Land.Village) > 0.2f);
        var made = Genesis.Put(world, kind, place, 0.05f);
        (made.Owner, made.God) = (person.Id, vow.God);
        return made;
    }
}
