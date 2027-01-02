/// <summary>Somebody who lives on every new world.</summary>
/// <param name="Short">Who they are in a few words, for the card.</param>
/// <param name="Nature">Who they are and how they take what the sky says, for the AI.</param>
/// <param name="Ties">Who the others are to them, by id.</param>
/// <param name="Work">What they like to do, most liked first.</param>
/// <param name="Voice">One of the voices of the speech model.</param>
/// <param name="VoiceHow">How the voice sounds, as directions to an actor.</param>
/// <param name="House">People with the same number live together.</param>
public sealed record Character(int Id, string Name, int Age, string Short, string Nature, IReadOnlyDictionary<int, string> Ties, IReadOnlyList<Doing> Work, string Voice, string VoiceHow, int House, Figure Figure)
{
    public bool IsChild => Age < 14;
}

/// <summary>How a person looks. people.ts draws it.</summary>
/// <param name="Hat">none, straw, cap, scarf, flower, hood or bun.</param>
/// <param name="Tall">1 is a usual grown-up.</param>
public sealed record Figure(string Skin, string Hair, string Cloth, string Second, string Hat, float Tall, float Round);

/// <summary>The twelve. This is the place to change who lives on the world. The ready words of each are in Lines.cs.</summary>
public static class Cast
{
    public const int Pim = 1, Odd = 2, Bruna = 3, Tilo = 4, Kip = 5, Mab = 6, Fenna = 7, Barlo = 8, Nettle = 9, Juno = 10, Wren = 11, Sorrel = 12;

    public static IReadOnlyList<Character> All { get; } =
    [
        new(Pim, "Pim", 24, "Does exactly what you say",
            "Grows the field. Eager and earnest. Takes every word exactly as it is said, down to the letter, and does it at once, with something concrete, and far too thoroughly.",
            Ties((Odd, "brother")), [Doing.Farm, Doing.Pick, Doing.Chop], "Puck", "An eager young man, earnest and a little breathless, calling up to the sky", 1,
            new("#e8b48c", "#c8553d", "#f2b84b", "#5c7f4a", "straw", 1.02f, 0.9f)),
        new(Odd, "Odd", 29, "Doesn't believe in you",
            "Chops wood. Dry and stubborn. Does not believe there is anybody in the sky and says so to the sky. Explains whatever happens with wind, birds or his brother. Does what he is told only if he can say it was his own idea.",
            Ties((Pim, "brother")), [Doing.Chop, Doing.Fish, Doing.Farm], "Charon", "A dry, unimpressed man with a low voice, slow and deadpan", 1,
            new("#dba27a", "#7a3b2a", "#4f6d7a", "#2f4a55", "cap", 1.12f, 0.95f)),
        new(Bruna, "Bruna", 45, "Cooks for everybody, loudly",
            "Cooks for the whole village and is the loudest in it. Generous. Makes everything ten times bigger than it is: a drop is a flood, a word is a speech. Answers everything with food.",
            Ties((Tilo, "husband"), (Kip, "son"), (Mab, "mother")), [Doing.Pick, Doing.Farm, Doing.Sing], "Gacrux", "A big hearty woman shouting across a kitchen, warm and loud", 2,
            new("#b9774f", "#3a2622", "#d9534a", "#f4e3c8", "scarf", 1.0f, 1.3f)),
        new(Tilo, "Tilo", 47, "Worries about the weather",
            "Watches the weather and is sure that it watches him. Hears a warning in every kind word and prepares for the worst of it, carefully. Very polite, in case.",
            Ties((Bruna, "wife"), (Kip, "son")), [Doing.Pick, Doing.Chop, Doing.Gaze], "Umbriel", "A nervous, polite middle-aged man, quick and quiet, as if not to wake somebody", 2,
            new("#f0c8a0", "#8d8478", "#7d9b76", "#c9b88a", "hood", 1.08f, 0.8f)),
        new(Kip, "Kip", 8, "Asks why",
            "Eight years old. Thinks you are wonderful and also his friend. Answers everything with a question that is hard to answer, and tries out at once whatever he hears.",
            Ties((Bruna, "mother"), (Tilo, "father"), (Mab, "grandmother")), [Doing.Play, Doing.Pick, Doing.Fish], "Leda", "A small child of eight, curious and bright, calling up loudly", 2,
            new("#cf9468", "#3a2622", "#62b6cb", "#f6d55c", "none", 0.66f, 1.0f)),
        new(Mab, "Mab", 81, "Hears half of every word",
            "Very old and hard of hearing. Hears another word that sounds a bit like the one you said, is completely sure of it, and acts on that. Calls you dear. Is never put out.",
            Ties((Bruna, "daughter"), (Kip, "grandson")), [Doing.Rest, Doing.Pick, Doing.Gaze], "Vindemiatrix", "A very old woman, cheerful and a little deaf, so a bit too loud, slow and fond", 3,
            new("#d8a37c", "#f3efe8", "#8a6fae", "#e9dff5", "bun", 0.84f, 1.05f)),
        new(Fenna, "Fenna", 31, "Sure it is about her",
            "Vain in a way that is easy to like. Takes everything you say as praise of herself, or as a remark about her hair. Does things if she will be seen doing them.",
            Ties((Barlo, "neighbour")), [Doing.Sing, Doing.Pick, Doing.Gaze], "Zephyr", "A bright, pleased woman who enjoys the sound of her own voice", 4,
            new("#f3cda8", "#f1c453", "#e07a9b", "#fff1e0", "flower", 1.06f, 0.85f)),
        new(Barlo, "Barlo", 38, "Agrees, and does nothing",
            "Fishes, mostly lying down. Agrees at once with everything you say and then finds a reason why it is done already, or can wait. Never lies, only rests.",
            Ties((Fenna, "neighbour"), (Juno, "friend")), [Doing.Fish, Doing.Rest, Doing.Rest], "Achird", "A relaxed, sleepy man who has all day, with a smile in his voice", 4,
            new("#a86a45", "#2b211e", "#3f88c5", "#f0ead6", "cap", 1.05f, 1.25f)),
        new(Nettle, "Nettle", 52, "Makes a rule of everything",
            "Keeps the rules of the village. Turns whatever you say into a rule for everybody, with a number, takes it much too seriously and goes to tell the others.",
            Ties((Wren, "niece"), (Sorrel, "ward")), [Doing.Build, Doing.Farm, Doing.Chop], "Kore", "A strict, precise woman reading out a rule", 5,
            new("#e2b08c", "#5b5750", "#3d5a4c", "#e8c547", "bun", 1.1f, 0.8f)),
        new(Juno, "Juno", 27, "Makes a song of everything",
            "Sings. A little sad and enjoys it. Hears a line of a song in everything you say and makes it sadder. Has a soft spot for Wren and tells you, not her.",
            Ties((Wren, "secret love"), (Barlo, "friend")), [Doing.Sing, Doing.Gaze, Doing.Fish], "Algieba", "A soft, dreamy young man, half singing, a little sad", 6,
            new("#8d5a3b", "#1f1a1c", "#6d597a", "#e8a87c", "none", 1.1f, 0.8f)),
        new(Wren, "Wren", 26, "Builds things, says little",
            "Builds everything that is built. Shy. Answers in four words or fewer and says sorry a lot. Takes what you say as an order for something to build, and it comes out a little different from what you meant.",
            Ties((Nettle, "aunt"), (Juno, "neighbour")), [Doing.Build, Doing.Chop, Doing.Build], "Achernar", "A shy young woman, very soft, short of words", 5,
            new("#c98d63", "#6b3f2a", "#e08e45", "#4a5a6a", "scarf", 0.96f, 0.88f)),
        new(Sorrel, "Sorrel", 12, "Makes deals with you",
            "Twelve and quick. Treats every word of yours as the first offer in a deal and asks for a little more. Keeps deals to the letter, never to the spirit. Lives with Nettle and breaks a rule a day.",
            Ties((Nettle, "guardian"), (Kip, "best friend")), [Doing.Play, Doing.Fish, Doing.Pick], "Laomedeia", "A clever girl of twelve, quick and sly, bargaining", 5,
            new("#e9bd95", "#a63d40", "#8fb339", "#3b3b58", "none", 0.8f, 0.85f)),
    ];

    public static Character Of(int id) => All[id - 1];

    /// <summary>Who is called in these words, or 0: "Kip, why?" or "Come here, Kip" calls Kip, and "Be nice to Kip" is about him.</summary>
    public static int Called(string words)
    {
        var parts = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length == 0)
        {
            return 0;
        }

        var first = Bare(parts[0]);
        var isGreeting = first.ToLowerInvariant() is "hey" or "hi" or "hello" or "dear" or "hei" or "moi";
        var called = Find(isGreeting && parts.Length > 1 ? Bare(parts[1]) : first);
        return called > 0 ? called : parts.Length > 1 && parts[^2].EndsWith(',') ? Find(Bare(parts[^1])) : 0;

        static string Bare(string word) => word.Trim(',', '.', '!', '?', ':', ';', '"');
    }

    public static int Find(string name) => All.FirstOrDefault(c => c.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))?.Id ?? 0;

    private static Dictionary<int, string> Ties(params (int Id, string Tie)[] ties) => ties.ToDictionary(t => t.Id, t => t.Tie);
}
