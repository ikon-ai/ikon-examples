public enum Trait
{
    [Description("Many teeth, claws, spikes, angry brows")] Fierce,
    [Description("Huge or many eyes, a long neck, feelers")] Curious,
    [Description("Small, eyes looking away, hiding behind its own arms or tail")] Shy,
    [Description("A big smile, bouncy shapes, bright colours")] Playful,
    [Description("A big mouth or belly, a tongue hanging out")] Greedy,
    [Description("Round soft shapes, a small smile, hearts or flowers")] Gentle,
    [Description("Half-closed eyes, drooping shapes")] Sleepy,
    [Description("A cape, a crown, a sword, a proud chest")] Brave,
    [Description("Odd mixed-up parts, crossed eyes, wobbly lines")] Silly,
    [Description("A frown, a flat mouth, heavy dark lines")] Grumpy,
}

/// <summary>How a creature sounds. The browser makes the sound itself (frontend-node/src/lib/meadow/voice.ts): it babbles, it reads nothing aloud.</summary>
public enum Voice
{
    [Description("High and quick, for small things")] Squeaky,
    [Description("Low and rough, for things with teeth")] Growly,
    [Description("Up and down like a tune")] Singing,
    [Description("Soft and airy")] Whispery,
    [Description("Deep and slow, for big things")] Booming,
    [Description("Dry and cracked, like a frog")] Croaky,
}

/// <summary>When a creature says something.</summary>
public enum Moment { Hello, Play, Chase, Flee, Hide, Share, Thanks, Touched }

/// <summary>Who a creature is. A model suggests it from how the creature was drawn, and <see cref="Of"/> makes whatever it said fit.</summary>
/// <param name="Because">What in the drawing each trait comes from, in a few words. Empty when nothing fit to show was said.</param>
public sealed record Nature(string Name, Voice Voice, IReadOnlyList<Trait> Traits, IReadOnlyList<string> Because, IReadOnlyDictionary<Moment, string> Lines)
{
    public const int TraitCount = 3;
    public const int LongestName = 20;
    public const int LongestLine = 64;
    public const int LongestBecause = 40;

    private static readonly string[] Names = ["Scribble", "Smudge", "Doodle", "Squiggle", "Crayon", "Blot", "Wiggle", "Scrawl", "Dot", "Zigzag", "Fuzz", "Inky"];

    private static readonly Dictionary<Moment, string[]> Plain = new()
    {
        [Moment.Hello] = ["Oh, hello.", "Hi there.", "Who are you?"],
        [Moment.Play] = ["Catch me.", "Again, again.", "Wheee."],
        [Moment.Chase] = ["I'm coming.", "Rrrr.", "You can't hide."],
        [Moment.Flee] = ["Eek.", "Not me.", "Too fast for you."],
        [Moment.Hide] = ["You can't see me.", "Shh.", "I'm not here."],
        [Moment.Share] = ["Have a berry.", "This one is for you.", "Half each."],
        [Moment.Thanks] = ["Yum, thank you.", "Mmm.", "Oh, for me?"],
        [Moment.Touched] = ["That tickles.", "Hey.", "Boing."],
    };

    /// <summary>Makes a nature of what a model said. What is missing or unusable comes from the creature's own number, so the same creature always gets the same.</summary>
    /// <param name="seed">A number of the creature's own.</param>
    public static Nature Of(string? name, Voice? voice, IEnumerable<Trait>? traits, IEnumerable<string>? because, IReadOnlyDictionary<Moment, string>? lines, int seed)
    {
        var random = new Random(seed);
        var given = (traits ?? []).Where(Enum.IsDefined).Distinct().Take(TraitCount).ToList();
        var reasons = (because ?? []).Take(given.Count).Select(b => Clean(b, LongestBecause) ?? "").ToList();

        foreach (var trait in Enum.GetValues<Trait>().OrderBy(_ => random.Next()))
        {
            if (given.Count < TraitCount && !given.Contains(trait))
            {
                given.Add(trait);
            }
        }

        while (reasons.Count < TraitCount)
        {
            reasons.Add("");
        }

        var said = Enum.GetValues<Moment>().ToDictionary(m => m, m => lines != null && lines.TryGetValue(m, out var line) && Clean(line, LongestLine) is { } clean ? clean : Plain[m][(int)(((uint)seed + (uint)m * 7) % (uint)Plain[m].Length)]);
        return new Nature(CleanName(name) ?? Names[random.Next(Names.Length)], voice is { } v && Enum.IsDefined(v) ? v : Enum.GetValues<Voice>()[random.Next(Enum.GetValues<Voice>().Length)], given, reasons, said);
    }

    /// <summary>The same creature with nothing a model wrote: a name and lines from the lists here.</summary>
    public Nature WithoutWords(int seed) => Of(null, Voice, Traits, null, null, seed);

    /// <summary>A name as it may be shown: letters, digits, spaces, hyphens and apostrophes.</summary>
    /// <returns>Null when nothing that can be a name is left.</returns>
    public static string? CleanName(string? name)
    {
        var kept = new string([.. (name ?? "").Normalize().Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '\'')]);
        kept = string.Join(' ', kept.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        if (kept.Length > LongestName)
        {
            // Whole words as long as there are any, so that a long name ends where a word does
            var cut = kept.LastIndexOf(' ', LongestName);
            kept = cut >= 2 ? kept[..cut] : kept[..LongestName];
        }

        return kept.Count(char.IsLetter) >= 2 ? kept : null;
    }

    /// <summary>The most that is read of what is written on a drawing.</summary>
    public const int LongestWritten = 200;

    /// <summary>What is written on a drawing, as it goes to the check.</summary>
    /// <returns>Empty when nothing is written. Null when something is written that can't be shown as a line: an address, or more than a drawing holds. That is not "no words", so the drawing is refused.</returns>
    public static string? Written(string? words) => string.IsNullOrWhiteSpace(words) ? "" : Clean(words, LongestWritten);

    /// <summary>One short line without addresses or line breaks.</summary>
    /// <returns>Null when it is empty, too long to be a line of a creature, or points somewhere.</returns>
    public static string? Clean(string? line, int longest)
    {
        var kept = string.Join(' ', new string([.. (line ?? "").Where(c => !char.IsControl(c) || c is '\n' or '\t')]).Split([' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));

        if (kept.Length == 0 || kept.Length > longest || kept.Contains("://", StringComparison.Ordinal) || kept.Contains("www.", StringComparison.OrdinalIgnoreCase) || kept.Contains('@', StringComparison.Ordinal))
        {
            return null;
        }

        return kept;
    }
}
