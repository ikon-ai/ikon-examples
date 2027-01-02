/// <summary>The words of a case as the AI writes them around a plot that is already proved. Nothing counts before <see cref="Draft.WhyNot"/> has let it through.</summary>
public sealed class Draft
{
    [Description("2 to 4 words")]
    public string Title { get; set; } = "";

    [Description("What happened, in one sentence of at most 22 words, with the scene's name and the time of the deed in it. Who did it is unknown, so name nobody")]
    public string Happened { get; set; } = "";

    [Description("The room where the suspects are asked, just after the deed, for an illustrator: in English, at most 60 words, with what was done plain to see and no people in it")]
    public string Room { get; set; } = "";

    [Description("The names of the places, in the order given")]
    public List<string> Places { get; set; } = [];

    [Description("The suspects, in the order given")]
    public List<SuspectDraft> Suspects { get; set; } = [];

    [Description("The things, in the order given")]
    public List<ThingDraft> Things { get; set; } = [];

    [Description("What really happened and why, told when the case is solved: 2 warm, funny sentences of at most 40 words in all")]
    public string Ending { get; set; } = "";

    /// <returns>Why the draft can't be used, in words for the writer to correct it by, or null.</returns>
    public string? WhyNot(Plot plot, IReadOnlyList<string> times) =>
        Places.Count != plot.Places ? $"There must be exactly {plot.Places} places." :
        Suspects.Count != plot.People ? $"There must be exactly {plot.People} suspects." :
        Things.Count != plot.Proofs.Count ? $"There must be exactly {plot.Proofs.Count} things." :
        Wording.WhyNot(Write("", "", plot, times, new Random(0)));

    /// <summary>The case, from a draft that was let through.</summary>
    /// <param name="random">Gives a voice to those who asked for one that is taken.</param>
    public Case Write(string id, string language, Plot plot, IReadOnlyList<string> times, Random random)
    {
        var voices = Cast.Assign([.. Suspects.Select(s => s.Voice)], random);
        IReadOnlyList<string> places = [.. Places.Select(Tidy)];
        string Say(string text) => language == "en" ? Wording.WithArticles(Tidy(text), places) : Tidy(text);
        return new Case(id, language, Tidy(Title), Say(Happened), "", plot, times, places,
            [.. Suspects.Select((s, i) => new Suspect(Tidy(s.Name), Tidy(s.Role), s.Look(), voices[i], Tidy(s.Manner), plot.LieOf(i) == null ? "" : Say(s.Confession), Say(s.Offended)))],
            [.. Things.Select(t => new Thing(Tidy(t.Name), t.Kind, Say(t.Text)))], Say(Ending));
    }

    /// <summary>Everything in it that people read or hear, for the check that it is fit for all ages.</summary>
    public string InAll() => string.Join("\n", [Title, Happened, Room, .. Places, .. Suspects.SelectMany(s => new[] { s.Name, s.Role, s.Manner, s.Confession, s.Offended }), .. Things.SelectMany(t => new[] { t.Name, t.Text }), Ending]);

    private static string Tidy(string text) => Rules.Clean(text, 500);
}

public sealed class SuspectDraft
{
    [Description("A first name of 3 to 9 letters that nobody famous is known by")]
    public string Name { get; set; } = "";

    [Description("Who they are, in 1 to 3 words, such as: the baker")]
    public string Role { get; set; } = "";

    [Description("How they talk, in English, at most 16 words: temper, a habit of speech, what they always come back to")]
    public string Manner { get; set; } = "";

    [Description("The name of a voice from the list that suits them. A different one for each")]
    public string Voice { get; set; } = "";

    [Description("Only for somebody who lies: what they burst out with when they are caught, 12 to 30 words, with where they really were, the time and the silly reason. Otherwise empty")]
    public string Confession { get; set; } = "";

    [Description("What they say when they are blamed for the deed but didn't do it, at most 14 words")]
    public string Offended { get; set; } = "";
    public Body Body { get; set; }
    public Skin Skin { get; set; }
    public Hair Hair { get; set; }
    public HairColor HairColor { get; set; }
    public Hat Hat { get; set; }
    public Glasses Glasses { get; set; }
    public FacialHair FacialHair { get; set; }
    public Outfit Outfit { get; set; }

    [Description("The colour of the clothes")]
    public Cloth Cloth { get; set; }

    [Description("A second colour, different from the first")]
    public Cloth Trim { get; set; }

    public Look Look() => new(Body, Skin, Hair, HairColor, Hat, Glasses, FacialHair, Outfit, Cloth, Trim == Cloth ? (Cloth == Cloth.Cream ? Cloth.Teal : Cloth.Cream) : Trim);
}

public sealed class ThingDraft
{
    [Description("1 to 3 words")]
    public string Name { get; set; } = "";
    public ThingKind Kind { get; set; }

    [Description("What a person sees who picks it up, at most 22 words, with the time, the place and the name it proves")]
    public string Text { get; set; } = "";
}
