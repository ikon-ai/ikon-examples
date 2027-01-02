/// <summary>The four teams. Each has an ink of its own, and the first two pull the rope against the other two.</summary>
public static class Teams
{
    public const int Count = 4;
    public const int Sides = 2;

    public static readonly string[] Names = ["Red", "Gold", "Blue", "Green"];
    public static readonly string[] SideNames = ["Red and Gold", "Blue and Green"];

    public static int SideOf(int team) => team < Count / Sides ? 0 : 1;
}

/// <summary>The kinds of animal. The pictures are in animals.ts, in the same order.</summary>
public static class Zoo
{
    public static readonly string[] Names = ["Bison", "Zebra", "Giraffe", "Rhino", "Elephant", "Ostrich", "Gazelle", "Warthog"];
}

/// <summary>One person's animal, or one that the computer plays.</summary>
public sealed class Animal
{
    /// <summary>The place in the herd, which the pages know the animal by. It is free again when the animal has gone.</summary>
    public required int Place { get; init; }

    /// <summary>The user id of its person. It never leaves the server.</summary>
    public required string Key { get; init; }

    public required int Team { get; init; }

    public required int Species { get; init; }

    public bool IsBot { get; init; }

    /// <summary>How well a computer animal plays, 0 to 1.</summary>
    public float Skill { get; init; }

    /// <summary>A name its person typed, once it has passed the check. Null until then.</summary>
    public string? Name { get; set; }

    /// <summary>A page of its person is open.</summary>
    public bool IsHere { get; set; }

    /// <summary>The step at which the last page closed.</summary>
    public int LeftAt { get; set; }

    /// <summary>The step at which a page last sent anything. A phone in a pocket sends nothing.</summary>
    public int HeardAt { get; set; }

    public int Points { get; set; }

    /// <summary>The points of the round that was played last.</summary>
    public int Gained { get; set; }

    // What the animal does in the round that is on

    /// <summary>-100, up the screen, to 100.</summary>
    public int Steer { get; set; }

    /// <summary>Taps that counted in this round.</summary>
    public int Taps { get; set; }

    /// <summary>The most taps a page of its person has told of in this round, counted or not.</summary>
    public int TapsTold { get; set; }

    /// <summary>The step at which the round began for the animal.</summary>
    public int RestAt { get; private set; }

    /// <summary>Taps that have already pulled the rope.</summary>
    public int TapsSeen { get; set; }

    public bool Hold { get; set; }

    /// <summary>The last beat the animal has tapped to.</summary>
    public int LastBeat { get; set; } = -1;

    // What the round has counted for the animal

    /// <summary>Steps in which the animal was awake. The beat round counts beats instead, and the run stops counting at the last fence.</summary>
    public int Played { get; set; }

    /// <summary>Steps in which it steered the way the herd had to go.</summary>
    public int Help { get; set; }

    public int OnBeats { get; set; }

    public int HeldTicks { get; set; }

    /// <summary>It was holding when its team was complete.</summary>
    public bool WasIn { get; set; }

    // The steps at which its last inputs counted, the oldest at _input
    private readonly int[] _inputs = [.. Enumerable.Repeat(-Show.Rate, Show.MostInputs)];
    private int _input;

    /// <summary>What the big screen calls it.</summary>
    public string Shown => Name ?? $"{Zoo.Names[Species]} {Place + 1}";

    /// <summary>Whether one more input counts at this step: at most <see cref="Show.MostInputs"/> in any second. One that counts is noted.</summary>
    public bool Takes(int tick)
    {
        if (tick - _inputs[_input] < Show.Rate)
        {
            return false;
        }

        _inputs[_input] = tick;
        _input = (_input + 1) % _inputs.Length;
        return true;
    }

    /// <summary>Clears what a round counted, before the next one.</summary>
    public void Rest(int tick)
    {
        (Steer, Taps, TapsTold, TapsSeen, RestAt) = (0, 0, 0, 0, tick);
        (Hold, LastBeat, Played, Help, OnBeats, HeldTicks, WasIn, Gained) = (false, -1, 0, 0, 0, 0, false, 0);
    }
}

/// <summary>Everybody in a room: who is which animal and in which team.</summary>
public sealed class Herd
{
    /// <summary>The most animals in one room, people and computer animals together.</summary>
    public const int Most = 600;

    private readonly Animal?[] _places = new Animal?[Most];
    private readonly Dictionary<string, Animal> _byKey = new(StringComparer.Ordinal);
    private readonly List<Animal> _all = [];
    private int _made;

    public IReadOnlyList<Animal> All => _all;

    /// <summary>Goes up whenever the big screen has to hear of the herd again.</summary>
    public int Revision { get; private set; }

    /// <summary>How many animals have a page open, or are played by the computer.</summary>
    public int Here { get; private set; }

    public Animal? Find(string key) => _byKey.GetValueOrDefault(key);

    public Animal? At(int place) => place >= 0 && place < Most ? _places[place] : null;

    /// <summary>The animals of each team, whether their pages are open or not.</summary>
    public int[] Sizes()
    {
        var sizes = new int[Teams.Count];

        foreach (var animal in _all)
        {
            sizes[animal.Team]++;
        }

        return sizes;
    }

    /// <summary>
    /// Gives a person their animal, the same one when they come back. A new animal goes to the smallest team. In a full herd a person takes
    /// the place of a computer animal.
    /// </summary>
    /// <returns>Null when the herd is full of people, or full and the newcomer is a computer animal.</returns>
    public Animal? Join(string key, int tick, bool isBot = false, float skill = 0)
    {
        if (_byKey.TryGetValue(key, out var known))
        {
            if (!known.IsHere)
            {
                known.IsHere = true;
                Here++;
                Revision++;
            }

            known.HeardAt = tick;
            return known;
        }

        var place = Array.IndexOf(_places, null);

        if (place < 0 && !isBot && _all.LastOrDefault(a => a.IsBot) is { } bot)
        {
            Remove(bot.Key);
            place = bot.Place;
        }

        if (place < 0)
        {
            return null;
        }

        var sizes = Sizes();
        var team = Array.IndexOf(sizes, sizes.Min());

        // Mixed, so that neighbours in a team are different animals
        var species = (int)((uint)(_made++ * 2654435761u) >> 13) % Zoo.Names.Length;
        var animal = new Animal { Place = place, Key = key, Team = team, Species = species, IsBot = isBot, Skill = skill, IsHere = true, HeardAt = tick };
        animal.Rest(tick);
        _places[place] = animal;
        _byKey[key] = animal;
        _all.Add(animal);
        Here++;
        Revision++;
        return animal;
    }

    /// <summary>Gives an animal a name that has passed the check.</summary>
    public void Name(Animal animal, string name)
    {
        animal.Name = name;
        Revision++;
    }

    /// <summary>The last page of a person has closed. The animal waits for them for a while.</summary>
    public void Leave(string key, int tick)
    {
        if (_byKey.TryGetValue(key, out var animal) && animal.IsHere)
        {
            animal.IsHere = false;
            animal.LeftAt = tick;
            animal.Hold = false;
            animal.Steer = 0;
            Here--;
            Revision++;
        }
    }

    /// <summary>Takes an animal out of the herd with its name and points.</summary>
    public bool Remove(string key)
    {
        if (!_byKey.Remove(key, out var animal))
        {
            return false;
        }

        _places[animal.Place] = null;
        _all.Remove(animal);
        Here -= animal.IsHere ? 1 : 0;
        Revision++;
        return true;
    }

    /// <summary>Takes out the animals whose people left before <paramref name="since"/>.</summary>
    public int Sweep(int since)
    {
        var gone = _all.Where(a => !a.IsHere && a.LeftAt < since).Select(a => a.Key).ToList();
        gone.ForEach(key => Remove(key));
        return gone.Count;
    }

    /// <summary>Takes everybody out.</summary>
    public void Clear()
    {
        _all.Select(a => a.Key).ToList().ForEach(key => Remove(key));
    }

    public int RemoveBots()
    {
        var bots = _all.Where(a => a.IsBot).Select(a => a.Key).ToList();
        bots.ForEach(key => Remove(key));
        return bots.Count;
    }
}
