/// <summary>What somebody wrote on the card.</summary>
/// <param name="Text">Everything they wrote, typed or by hand.</param>
public sealed record Source(string Id, string Name, string Text);

/// <summary>A line to sing.</summary>
/// <param name="From">The signatures it comes from. Only a line of the chorus has none.</param>
/// <param name="Quote">The words in them that it is about.</param>
public sealed record Verse(string Text, IReadOnlyList<string> From, string Quote = "");

/// <summary>The words of a song before anybody has sung them.</summary>
/// <param name="Couplets">Pairs of lines that rhyme.</param>
/// <param name="Chorus">Two lines that rhyme, with the name of whom the card is for.</param>
public sealed record Lyrics(string Language, IReadOnlyList<(Verse First, Verse Second)> Couplets, (string First, string Second) Chorus)
{
    /// <summary>After how many couplets everybody sings the chorus.</summary>
    private const int BetweenChoruses = 3;

    /// <summary>All lines in the order they are sung.</summary>
    public IReadOnlyList<Verse> InOrder()
    {
        var lines = new List<Verse>();

        foreach (var part in Couplets.Chunk(BetweenChoruses))
        {
            lines.AddRange(part.SelectMany(c => new[] { c.First, c.Second }));
            lines.AddRange([new Verse(Chorus.First, []), new Verse(Chorus.Second, [])]);
        }

        return lines;
    }

    /// <summary>The words as a music model reads them.</summary>
    public string ToSing()
    {
        var parts = Couplets.Chunk(BetweenChoruses).Select((part, i) =>
            $"[Verse {i + 1}]\n{string.Join("\n", part.SelectMany(c => new[] { c.First.Text, c.Second.Text }))}\n\n[Chorus]\n{Chorus.First}\n{Chorus.Second}");
        return string.Join("\n\n", parts);
    }
}

/// <summary>What the words of a song must be like. A line without a source is never sung.</summary>
public static class LyricRules
{
    /// <summary>What fits into the longest song that the music model makes.</summary>
    public const int MostCouplets = 9;
    public const int LongestLine = 70;
    public const int FewestSyllables = 4;
    public const int MostSyllables = 13;

    /// <returns>Why two lines can't be sung, or null when they can.</returns>
    public static string? WhyNot(Verse first, Verse second, IReadOnlyDictionary<string, Source> sources, Ear ear) =>
        WhyNotFrom(first, sources) ?? WhyNotFrom(second, sources) ?? WhyNotSung(first.Text, second.Text, ear);

    /// <returns>Why two lines can't be the chorus, or null when they can.</returns>
    public static string? WhyNotChorus(string first, string second, string name, Ear ear) =>
        !Plain($"{first} {second}").Contains(Plain(name), StringComparison.Ordinal) ? $"The chorus must have the name {name}" : WhyNotSung(first, second, ear);

    /// <returns>Why the line doesn't come from what it says it comes from.</returns>
    public static string? WhyNotFrom(Verse line, IReadOnlyDictionary<string, Source> sources)
    {
        if (line.From.Count == 0)
        {
            return $"«{line.Text}» comes from nobody";
        }

        if (line.From.FirstOrDefault(id => !sources.ContainsKey(id)) is { } stranger)
        {
            return $"«{line.Text}» comes from {stranger}, who isn't on the card";
        }

        var quote = Plain(line.Quote);

        if (quote.Length == 0 || !line.From.Any(id => $" {Plain(sources[id].Text)} ".Contains($" {quote} ", StringComparison.Ordinal)))
        {
            return $"«{line.Quote}» isn't what {string.Join(" or ", line.From)} wrote. Copy the words exactly";
        }

        return null;
    }

    private static string? WhyNotSung(string first, string second, Ear ear)
    {
        foreach (var line in new[] { first, second })
        {
            if (string.IsNullOrWhiteSpace(line) || line.Length > LongestLine || line.AsSpan().IndexOfAny('\n', '[', ']') >= 0)
            {
                return $"«{line}» must be one line of at most {LongestLine} letters";
            }

            if (ear.Syllables(line) is < FewestSyllables or > MostSyllables)
            {
                return $"«{line}» has {ear.Syllables(line)} syllables. {FewestSyllables + 2} to {MostSyllables - 2} are easy to sing";
            }
        }

        if (ear.Syllables(first) is { } one && ear.Syllables(second) is { } two && Math.Abs(one - two) > ear.Slack)
        {
            return $"«{first}» has {one} syllables and «{second}» has {two}. They must be about the same";
        }

        return ear.Rhymes(first, second) switch
        {
            false => $"«{Ear.LastWord(first)}» and «{Ear.LastWord(second)}» don't rhyme",
            _ => Ear.LastWord(first) == Ear.LastWord(second) ? $"Both lines end with «{Ear.LastWord(first)}»" : null,
        };
    }

    /// <summary>The words without marks and capitals, so that a quote is found however it was typed.</summary>
    public static string Plain(string text) =>
        string.Join(' ', Regex.Split(text.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Replace('’', '\''), @"[^\p{L}\p{M}\p{N}']+").Select(w => w.Trim('\'')).Where(w => w.Length > 0));
}
