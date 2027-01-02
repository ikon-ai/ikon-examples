/// <summary>What a person is doing. The names are those of DOING in people.ts, in the same order.</summary>
public enum Doing { Idle, Sleep, Eat, Pick, Farm, Fish, Chop, Build, Chat, Play, Rest, Pray, Dance, Sing, Give, Shelter, Plant, Stack, Gaze, Guard, Tell, Held, Tumble }

/// <summary>What a person carries. The order is that of CARRY in people.ts.</summary>
public enum Carry { None, Basket, Wood, Fish, Stone, Seedling }

/// <summary>What stands on the ground. The order is that of KIND in shapes.ts.</summary>
public enum Kind { Tree, Bush, Rock, Field, Hut, Fire, Flowers, Stones, Tower, Bench, Lantern, Shrine, Boat, Fish }

/// <summary>What a day was about. A shrine shows it. The order is that of SIGN in shapes.ts.</summary>
public enum Sign { Word, Rain, Tree, Star, Fish, Rock, Flight, Sheep }

/// <summary>How a person takes what the sky says.</summary>
public enum Take { Gladly, Literally, TooSeriously, Proudly, Doubtfully, Grudgingly, Misheard, NotAtAll }

/// <summary>What a person can take up because the sky spoke. Vows.cs says what each does to the world.</summary>
public enum Deed { Nothing, BringFood, Apologize, Befriend, Follow, Avoid, PlantTrees, PlantFlowers, StackStones, BuildTower, BuildBench, GatherFood, GoFishing, ChopWood, Dance, Sing, SitStill, WalkAround, WatchStars, GuardIt, TellEverybody, StopWorking }

/// <summary>What a prayer asks for.</summary>
public enum Need { Talk, Rain, Tree, Star, Fish, MoveRock, MoveCloud, Company, Welcome }

/// <summary>How people celebrate.</summary>
public enum Rite { Dance, HoldHandsUp, HopOnOneLeg, SitInSilence, Sing, WalkInCircle }

/// <param name="God">Whose doing it was, or empty.</param>
/// <param name="Weight">1 for small talk to 5 for something they will tell their grandchildren.</param>
public sealed record Memory(int Day, string Text, string God, int Weight, int About = 0, bool IsHearsay = false);

/// <summary>What somebody does for a while because of something the sky said.</summary>
public sealed record Vow(Deed Deed, int Whom, int Left, int Done, Take Take, string God, string Because, double NextAt);

public sealed class Person
{
    public required int Id { get; init; }
    public int Place { get; set; }

    /// <summary>The way ahead, nearest place first.</summary>
    public List<int> Way { get; set; } = [];

    /// <summary>How far towards the first place of the way, 0 to 1.</summary>
    public float Step { get; set; }

    public Doing Doing { get; set; }

    /// <summary>What they do when they get there.</summary>
    public Doing Next { get; set; }

    /// <summary>When the present doing ends, in world seconds.</summary>
    public double Until { get; set; }

    public int With { get; set; }
    public Carry Carry { get; set; }

    /// <summary>0 is just fed and 1 is very hungry.</summary>
    public float Hunger { get; set; } = 0.3f;

    /// <summary>0 is full of company and 1 is lonely.</summary>
    public float Lonely { get; set; } = 0.3f;

    /// <summary>-1 to 1.</summary>
    public float Mood { get; set; } = 0.2f;

    public double WetUntil { get; set; }
    public double ColdUntil { get; set; }
    public double LazyUntil { get; set; }

    /// <summary>What they feel for the others, by id, -100 to 100.</summary>
    public Dictionary<int, int> Likes { get; set; } = [];

    /// <summary>What they feel for each god, by key, -100 to 100.</summary>
    public Dictionary<string, int> Trust { get; set; } = [];

    /// <summary>What they last said they think of each god, by key.</summary>
    public Dictionary<string, string> Thinks { get; set; } = [];

    public List<Memory> Memories { get; set; } = [];
    public Vow? Vow { get; set; }

    /// <summary>Whether what they do now is for the vow.</summary>
    public bool IsOnVow { get; set; }

    [JsonIgnore]
    public string HeldBy { get; set; } = "";

    [JsonIgnore]
    public Vector3 HeldAt { get; set; }

    [JsonIgnore]
    public Character Who => Cast.Of(Id);

    [JsonIgnore]
    public bool IsMoving => Way.Count > 0;
}

public sealed class Thing
{
    public required int Id { get; init; }
    public required Kind Kind { get; init; }
    public int Place { get; set; }

    /// <summary>Trees and fields grow, bushes ripen, buildings rise: 0 to 1.</summary>
    public float Size { get; set; } = 1;

    /// <summary>Which sort of tree, which house, which sign.</summary>
    public int Look { get; set; }

    /// <summary>The god it is for or from, or empty.</summary>
    public string God { get; set; } = "";

    /// <summary>The person who makes it, or 0 for everybody.</summary>
    public int Owner { get; set; }

    /// <summary>A field's water, 0 to 1.</summary>
    public float Water { get; set; }

    [JsonIgnore]
    public string HeldBy { get; set; } = "";

    [JsonIgnore]
    public Vector3 HeldAt { get; set; }
}

public sealed class Cloud
{
    public required int Id { get; init; }
    public Spot At { get; set; }

    /// <summary>Seconds of rain left in it. 0 is a fair-weather cloud.</summary>
    public float Rain { get; set; }

    /// <summary>Who called it, or empty for a cloud of the weather's own.</summary>
    public string God { get; set; } = "";

    [JsonIgnore]
    public string HeldBy { get; set; } = "";
}

public sealed class Sheep
{
    public required int Id { get; init; }
    public int Place { get; set; }
    public int To { get; set; } = -1;
    public float Step { get; set; }
    public double Until { get; set; }

    [JsonIgnore]
    public string HeldBy { get; set; } = "";

    [JsonIgnore]
    public Vector3 HeldAt { get; set; }
}

/// <summary>A direction from the middle of the world.</summary>
public readonly record struct Spot(float X, float Y, float Z)
{
    public static implicit operator Vector3(Spot s) => new(s.X, s.Y, s.Z);

    public static implicit operator Spot(Vector3 v) => new(MathF.Round(v.X, 4), MathF.Round(v.Y, 4), MathF.Round(v.Z, 4));
}

/// <summary>A star that a god lit.</summary>
public sealed record Star(int Id, Spot At, string God);

/// <summary>Somebody who looks down on the world.</summary>
/// <param name="Key">Made from the user's id, which itself is not kept in the world.</param>
/// <param name="Since">When they came. The default is from before names were checked.</param>
public sealed record God(string Key, string Name, int Color, DateTimeOffset Since = default);

/// <param name="Text">A whole sentence about people by name, without the final full stop.</param>
public sealed record Happening(double Time, int Day, Sign Sign, string God, string Text, int Weight, int Who);

/// <summary>What people made of something that really happened.</summary>
public sealed record Belief(int Day, string Name, string Saying, int By, Sign Sign, Rite Rite, string God, string Because);

public sealed class Prayer
{
    public required int Id { get; init; }
    public required int Who { get; init; }
    public required Need Need { get; init; }

    /// <summary>The ready line that asks for it.</summary>
    public required string Line { get; init; }

    /// <summary>What was said. Empty until it is.</summary>
    public string Words { get; set; } = "";

    public required double Since { get; init; }

    /// <summary>The place it is about, or -1.</summary>
    public int Target { get; init; } = -1;
}

/// <summary>A whole world and everything that is kept of it.</summary>
public sealed class World
{
    public const double DayLength = 240;
    public const int MostMemories = 10;
    public const int MostStory = 80;

    public required int Seed { get; init; }

    /// <summary>World seconds. Noon in the village is at every whole day.</summary>
    public double Time { get; set; }

    public ulong Dice { get; set; }
    public int LastId { get; set; } = 100;
    public int Food { get; set; } = 14;
    public int Wood { get; set; } = 6;
    public List<Person> People { get; set; } = [];
    public List<Thing> Things { get; set; } = [];
    public List<Cloud> Clouds { get; set; } = [];
    public List<Sheep> Sheep { get; set; } = [];
    public List<Star> Stars { get; set; } = [];
    public List<God> Gods { get; set; } = [];
    public List<Happening> Story { get; set; } = [];
    public List<Belief> Beliefs { get; set; } = [];

    /// <summary>The language that the gods speak, in English.</summary>
    public string Language { get; set; } = "English";

    /// <summary>Ready lines that were said, so that they come again only when all have been.</summary>
    public List<string> Said { get; set; } = [];

    public Prayer? Prayer { get; set; }

    /// <summary>Who prayed lately, the last one at the end.</summary>
    public List<int> Prayed { get; set; } = [];

    public double PrayerAfter { get; set; }
    public double RainAfter { get; set; }
    public double FeastUntil { get; set; }
    public int FeastOf { get; set; } = -1;

    [JsonIgnore]
    public Queue<Cue> Cues { get; } = new();

    [JsonIgnore]
    public Land Land => field ??= new Land(Seed);

    [JsonIgnore]
    public int Day => (int)Math.Floor((Time + DayLength / 2) / DayLength);

    /// <summary>The time in the village, 0 to 24.</summary>
    [JsonIgnore]
    public double Hour => (Time / DayLength * 24 + 12) % 24;

    /// <summary>Where the sun is. stage.ts has the same sum.</summary>
    [JsonIgnore]
    public Vector3 Sun
    {
        get
        {
            var turn = Time / DayLength * Math.Tau;
            return new Vector3((float)Math.Sin(turn) * 0.878f, 0.479f, (float)Math.Cos(turn) * 0.878f);
        }
    }

    public Person Find(int id) => People[id - 1];

    public Thing? At(int place) => Things.FirstOrDefault(t => t.Place == place && t.HeldBy.Length == 0);

    public bool IsFree(int place) => Land.IsLand(place) && At(place) == null;

    public bool IsDark(int place) => Vector3.Dot(Globe.Places[place], Sun) < -0.05f;

    public God? GodOf(string key) => Gods.FirstOrDefault(g => g.Key == key);

    public string NameOf(string key) => GodOf(key)?.Name ?? "the sky";

    public int NewId() => ++LastId;

    /// <summary>0 up to 1. Each world has its own random numbers, so that the same world develops in the same way in a test.</summary>
    public double Roll()
    {
        Dice += 0x9E3779B97F4A7C15;
        var z = Dice;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
        return ((z ^ (z >> 31)) >> 11) / (double)(1UL << 53);
    }

    public T Pick<T>(IReadOnlyList<T> from) => from[(int)(Roll() * from.Count)];

    public void Tell(Sign sign, string god, string text, int weight, int who)
    {
        Story.Add(new Happening(Time, Day, sign, god, text, weight, who));

        if (Story.Count > MostStory)
        {
            Story.Remove(Story.MinBy(h => (h.Weight, h.Time))!);
        }
    }
}

public enum CueKind { Say, Chat, Splash, Sprout, Rise, Spark, Bonk, Harvest, Feast, Answered }

/// <summary>Something that people at a screen should see or hear at once.</summary>
/// <param name="Line">For Say: the ready line.</param>
public sealed record Cue(CueKind Kind, int Who = 0, int Other = 0, Vector3 At = default, string Line = "", string God = "");
