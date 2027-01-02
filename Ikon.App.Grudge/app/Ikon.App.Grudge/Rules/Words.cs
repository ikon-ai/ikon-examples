/// <summary>Checks on words: what people call themselves, what they say to the boss, and what an AI wants him to say.</summary>
public static class Words
{
    public const int LongestName = 14;
    public const int LongestTalk = 240;

    // He calls people by these until their own name has been checked
    private static readonly string[] Nicknames =
    [
        "Noodle", "Pickle", "Button", "Biscuit", "Waffle", "Pebble", "Turnip", "Muffin", "Sprout", "Pretzel", "Dumpling", "Radish",
        "Teapot", "Crumpet", "Marble", "Bagel", "Peanut", "Slipper", "Acorn", "Pudding", "Gherkin", "Mitten", "Parsnip", "Kettle",
    ];

    /// <summary>A name that nobody else in the arena has.</summary>
    public static string Nickname(string id, IEnumerable<string> taken)
    {
        var used = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Always the same for the same person
        var start = (int)(id.Aggregate(17u, (sum, c) => sum * 31 + c) % (uint)Nicknames.Length);
        return Enumerable.Range(0, Nicknames.Length).Select(i => Nicknames[(start + i) % Nicknames.Length]).FirstOrDefault(n => !used.Contains(n)) ?? $"Noodle {used.Count}";
    }

    /// <summary>What people are called in a list. Whoever has chosen no name has a nickname.</summary>
    public static IReadOnlyList<string> NamesOf(IEnumerable<(string Id, string? Name)> people)
    {
        var names = new List<string>();

        foreach (var (id, name) in people)
        {
            names.Add(string.IsNullOrEmpty(name) ? Nickname(id, names) : name);
        }

        return names;
    }

    /// <returns>The name as it may be shown once it has been checked, or null when it can't be a name.</returns>
    public static string? CleanName(string? name)
    {
        var plain = Regex.Replace(new string([.. (name ?? "").Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '\'')]), @"\s+", " ").Trim();
        return plain.Length > LongestName ? plain[..LongestName].TrimEnd() : plain.Any(char.IsLetter) ? plain : null;
    }

    /// <summary>
    /// Whether an AI's line may be added to a fact. It must not make claims of its own, so it has no number and names nobody.
    /// </summary>
    public static bool IsBoast(string line, IEnumerable<string> names) =>
        line.Length is > 0 and <= 140 && !line.Contains('\n') && !line.Any(char.IsDigit) && !names.Any(name => Names(line, name));

    /// <summary>Whether an answer to somebody may be said: short, and without numbers that nobody counted.</summary>
    public static bool IsAnswer(string line) => line.Length is > 0 and <= 220 && !line.Contains('\n') && !line.Any(char.IsDigit);

    /// <param name="scores">What a safety model found, 0 to 1 for each kind.</param>
    public static bool IsForAllAges(IEnumerable<(string Kind, double Score)> scores) => scores.All(s => !(s.Score >= Limit(s.Kind)));

    // Slapstick is full of threats and insults, so those have to be meant before they count
    private static double Limit(string kind) =>
        kind.StartsWith("sexual", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("hate", StringComparison.OrdinalIgnoreCase) || kind.StartsWith("self", StringComparison.OrdinalIgnoreCase) ? 0.25 : 0.75;

    private static bool Names(string line, string name) => Regex.IsMatch(line, $@"(?<!\p{{L}}){Regex.Escape(name)}(?!\p{{L}})", RegexOptions.IgnoreCase);
}
