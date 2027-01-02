/// <summary>What somebody does in a job. In a small group, one friend can have more than one role.</summary>
[Flags]
public enum Role
{
    None = 0,
    Sneaker = 1,

    /// <summary>Sees the building from above, with the guards and their rounds.</summary>
    Map = 2,

    /// <summary>Hears what the guards tell each other.</summary>
    Radio = 4,

    /// <summary>Works the lights, the locks and the lift.</summary>
    Hands = 8,
}

/// <summary>Somebody in the room.</summary>
public sealed record Person(int Id, string Name, Role Role)
{
    /// <summary>For people who haven't written one.</summary>
    public static readonly string[] Names = ["Moth", "Whisper", "Slipper", "Button", "Pocket", "Feather", "Biscotti", "Shadow"];
}

public static class Crew
{
    /// <summary>A ready name that nobody in the room has.</summary>
    public static string FreeName(IEnumerable<Person> people) => Person.Names.FirstOrDefault(n => people.All(p => p.Name != n)) ?? Person.Names[^1];

    /// <summary>Whether a building that has just been drawn begins at once. It never ends a job that is being played, but for somebody alone who still waits at the list of buildings.</summary>
    public static bool BeginsAtOnce(bool isUnderWay, int people, bool wisherWaitsAtList) => !isUnderWay || people == 1 && wisherWaitsAtList;

    /// <summary>Who a member of the crew talks to: a guard of this building by number, or -1 for the sneaker. A guard chosen in another building may not be in this one.</summary>
    public static int Callee(int chosen, int guards) => chosen >= 0 && chosen < guards ? chosen : -1;

    /// <summary>The first person sneaks. The others share the three other roles, and with more than three some have the same.</summary>
    public static ImmutableList<Person> Share(ImmutableList<Person> people)
    {
        var crew = people.Count - 1;
        return
        [
            .. people.Select((p, i) => p with
            {
                Role = i == 0 ? Role.Sneaker : crew switch
                {
                    1 => Role.Map | Role.Radio | Role.Hands,
                    2 => i == 1 ? Role.Map : Role.Radio | Role.Hands,
                    _ => ((i - 1) % 3) switch { 0 => Role.Map, 1 => Role.Radio, _ => Role.Hands },
                },
            }),
        ];
    }
}
