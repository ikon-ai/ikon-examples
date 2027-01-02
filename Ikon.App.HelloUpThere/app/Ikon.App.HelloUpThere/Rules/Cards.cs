/// <summary>What tapping a person shows.</summary>
public sealed record Card(int Id, string Name, string Short, string Now, string AboutMe, IReadOnlyList<(string Name, int Color, string Thinks)> AboutOthers, IReadOnlyList<string> Remembers, IReadOnlyList<string> Feels);

/// <summary>What a person's card says, in a few plain words.</summary>
public static class Cards
{
    private const int MostMemories = 3;

    public static Card Of(World world, Person person, string god)
    {
        var others = world.Gods.Where(g => g.Key != god && person.Trust.ContainsKey(g.Key)).OrderByDescending(g => Math.Abs(person.Trust[g.Key])).Take(2).Select(g => (g.Name, g.Color, Opinion(person, g.Key))).ToList();
        var strongest = person.Likes.Where(l => l.Value is > 35 or < -10).OrderByDescending(l => l.Value < 0).ThenByDescending(l => l.Value).Take(2);
        return new Card(person.Id, person.Who.Name, person.Who.Short, Now(world, person), Opinion(person, god), others,
            [.. person.Memories.AsEnumerable().Reverse().OrderByDescending(m => m.Weight).Take(MostMemories).Select(m => m.Text)],
            [.. strongest.Select(l => $"{Life.Capital(Talks.Feeling(l.Value))} {Cast.Of(l.Key).Name}{(person.Who.Ties.TryGetValue(l.Key, out var tie) ? $", {(person.Who.IsChild || person.Id != Cast.Juno ? tie : "in secret")}" : "")}")]);
    }

    /// <summary>What somebody thinks of a god: their own last words on it, or what follows from how much they trust them.</summary>
    public static string Opinion(Person person, string god) => person.Thinks.GetValueOrDefault(god) is { Length: > 0 } said ? said : person.Trust.GetValueOrDefault(god) switch
    {
        > 45 => "Would follow you off a cliff",
        > 20 => "Tells everybody you are a friend",
        > 6 => "Thinks you mean well",
        >= -6 => person.Id == Cast.Odd ? "Doesn't think you are there" : "Isn't sure about you yet",
        > -20 => "Keeps an eye on the sky",
        _ => "Has a few things to say to you",
    };

    public static string Now(World world, Person person)
    {
        if (person.Doing == Doing.Held)
        {
            return "Up in the air";
        }

        if (person.IsOnVow && person.Vow is { } vow)
        {
            return Vows.Say(vow);
        }

        var doing = person.IsMoving ? person.Next : person.Doing;
        return doing switch
        {
            Doing.Sleep => person.IsMoving ? "Going to bed" : "Asleep",
            Doing.Eat => "Having dinner",
            Doing.Pick => "Picking berries",
            Doing.Farm => "Working in the field",
            Doing.Fish => "Fishing",
            Doing.Chop => "Chopping wood",
            Doing.Build => "Building",
            Doing.Chat when person.With > 0 => person.IsMoving ? $"Going to see {Cast.Of(person.With).Name}" : $"Talking to {Cast.Of(person.With).Name}",
            Doing.Play => "Playing",
            Doing.Pray => "Asking you for something",
            Doing.Dance => "Dancing",
            Doing.Sing => "Singing",
            Doing.Shelter => "Hiding from the rain",
            Doing.Gaze => "Looking at the sky",
            Doing.Tumble => "Getting up again",
            _ => person.ColdUntil > world.Time ? "Has a cold" : "Resting",
        };
    }
}
