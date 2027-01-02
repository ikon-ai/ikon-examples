/// <summary>What the AI that speaks as a suspect gives back. Nothing in it counts before <see cref="Testimony.Check"/> has let it through.</summary>
public sealed class Answer
{
    [Description("What the suspect says aloud, in the language of the question: one or two short sentences, at most 28 words")]
    public string Say { get; set; } = "";

    [Description("The times of your day that you told about in these words, exactly as listed, at most 2. Empty when you told none")]
    public List<string> Told { get; set; } = [];

    public Mood Face { get; set; }
}

/// <summary>What a suspect knows, and whether their words keep to it.</summary>
public static class Testimony
{
    private const int LongestAnswer = 260;

    /// <summary>
    /// Everything the AI gets to know about the suspect it speaks as. It holds their own story and nobody else's. While they lie, it holds the lie and doesn't call it one, and it never says who did it,
    /// so no question can bring that out.
    /// </summary>
    public static string BriefOf(Play play, int who)
    {
        var (c, me, isCaught) = (play.Case, play.Case.Suspects[who], play.Caught.Contains(who));
        var day = string.Join("\n", c.Times.Select((time, t) => $"- {time}: {InWords(c, c.Plot.StoryOf(who, t, isCaught))}"));
        var others = string.Join(", ", c.Suspects.Where(s => s != me).Select(s => $"{s.Name} ({s.Role})"));
        var things = string.Join("; ", play.Board.Where(b => b.IsThing).Select(b => $"{c.Things[b.Index].Name}: {c.Things[b.Index].Text}"));
        return $"""
            You are {me.Name}, {me.Role}. How you talk: {me.Manner}
            What happened: {c.Happened}

            Your day, which is all you know:
            {day}
            {(isCaught ? $"You were caught out about {c.Times[c.Plot.LieOf(who)!.Time]}, and have said: «{me.Confession}» You are relieved and a little embarrassed, and hide nothing now." : $"You don't like to be asked about {c.Times[c.Plot.Touchy[who]]}. It makes you fidget, but what is written above is what you say about it.")}
            The others here: {others}. You don't know where they were, except when your day says so.
            {(things.Length > 0 ? $"The detectives have found: {things}" : "")}
            """.TrimEnd();
    }

    private static string InWords(Case c, Story story) =>
        $"{c.Places[story.Place]}, {(story.With.Count == 0 ? "with nobody else there" : $"together with {string.Join(" and ", story.With.Select(w => c.Suspects[w].Name))}")}";

    /// <summary>Holds an answer to the facts.</summary>
    /// <returns>The times the suspect has told about, or why the answer can't be used, in words for the AI to correct it by.</returns>
    public static (IReadOnlyList<int> Told, string? Refused) Check(Play play, int who, string question, Answer answer)
    {
        var (c, isCaught) = (play.Case, play.Caught.Contains(who));
        var say = answer.Say.Trim();

        if (say.Length is 0 or > LongestAnswer)
        {
            return ([], "Say one or two short sentences.");
        }

        var stories = Enumerable.Range(0, Plot.Times).Select(t => c.Plot.StoryOf(who, t, isCaught)).ToList();

        // A time counts only with its place in the answer, or in a question that is answered with yes. "I was busy at 3:00" tells nothing
        var told = answer.Told.Select(t => IndexOfTime(c, t)).Where(t => t >= 0 && (Mentions(say, c.Places[stories[t].Place]) || Mentions(question, c.Places[stories[t].Place]))).Distinct().ToList();

        for (var place = 0; place < c.Places.Count; place++)
        {
            if (!Mentions(say, c.Places[place]) || told.Any(t => stories[t].Place == place) || Mentions(question, c.Places[place]) || Mentions(c.Happened, c.Places[place]))
            {
                continue;
            }

            var could = stories.Where(s => s.Place == place).ToList();

            if (could.Count == 0)
            {
                return ([], $"You weren't in this place: {c.Places[place]}. Tell only what your day says.");
            }

            // They told it and forgot to list it. With two times to choose from, the time they mean is in the words or nowhere
            if (could.Count == 1 || could.Any(s => say.Contains(c.Times[s.Time], StringComparison.Ordinal)))
            {
                told.Add((could.Count == 1 ? could[0] : could.First(s => say.Contains(c.Times[s.Time], StringComparison.Ordinal))).Time);
            }
        }

        var strangers = c.Suspects.Where((s, i) => i != who && Mentions(say, s.Name) && !Mentions(question, s.Name) && !told.Any(t => stories[t].With.Contains(i))).Select(s => s.Name).ToList();
        return strangers.Count > 0 ? ([], $"You said something about {string.Join(" and ", strangers)} that your day doesn't. Leave that out.") : (told, null);
    }

    private static int IndexOfTime(Case c, string told) => c.Times.ToList().FindIndex(t => told.Contains(t, StringComparison.Ordinal));

    /// <summary>Whether a text has a name in it, in any of its forms: a place in a Finnish sentence rarely ends as it does on the board.</summary>
    public static bool Mentions(string text, string name)
    {
        var key = StemOf(name);
        return HasNoSpaces(name)
            ? text.Contains(key, StringComparison.Ordinal)
            : WordsOf(text).Any(w => w.StartsWith(key, StringComparison.Ordinal) && w.Length <= name.Length + 6);
    }

    /// <summary>The part of a name that stays the same in every form. Two names in a case never share it.</summary>
    public static string StemOf(string name)
    {
        if (HasNoSpaces(name))
        {
            return name.Trim();
        }

        var longest = WordsOf(name).MaxBy(w => w.Length) ?? "";
        return longest[..(longest.Length switch { <= 4 => longest.Length, <= 6 => longest.Length - 1, _ => (longest.Length * 2 + 2) / 3 })];
    }

    private static IEnumerable<string> WordsOf(string text) =>
        new string([.. text.Normalize(NormalizationForm.FormC).ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    // Japanese is written without spaces between the words
    private static bool HasNoSpaces(string name) => name.Any(ch => ch is >= '\u3040' and <= '\u9FFF');
}
