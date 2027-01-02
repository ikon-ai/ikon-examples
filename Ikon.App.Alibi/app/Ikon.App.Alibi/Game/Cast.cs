/// <summary>The voices suspects can have. All speak every language of the app.</summary>
public static class Cast
{
    private static readonly IReadOnlyDictionary<string, string> Voices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Aria"] = "woman, middle-aged, expressive",
        ["Sarah"] = "woman, young, soft",
        ["Laura"] = "woman, young, upbeat",
        ["Charlotte"] = "woman, young, dreamy",
        ["Alice"] = "woman, middle-aged, confident, British",
        ["Matilda"] = "woman, middle-aged, friendly",
        ["Jessica"] = "woman, young, lively",
        ["Lily"] = "woman, middle-aged, warm, British",
        ["Roger"] = "man, middle-aged, confident",
        ["Charlie"] = "man, young, casual, Australian",
        ["George"] = "man, middle-aged, warm, British",
        ["Callum"] = "man, middle-aged, gravelly",
        ["Liam"] = "man, young, clear",
        ["Will"] = "man, young, friendly",
        ["Eric"] = "man, middle-aged, friendly",
        ["Brian"] = "man, middle-aged, deep",
        ["Daniel"] = "man, middle-aged, authoritative, British",
        ["Bill"] = "man, old, trustworthy",
    };

    public static string List => string.Join("; ", Voices.Select(v => $"{v.Key}: {v.Value}"));

    /// <summary>Gives everybody a voice of their own: the one asked for if it exists and is free, or else one of the same kind.</summary>
    public static IReadOnlyList<string> Assign(IReadOnlyList<string> wishes, Random random)
    {
        var taken = new List<string>();

        foreach (var wish in wishes)
        {
            var known = Voices.Keys.FirstOrDefault(v => v.Equals(wish.Trim(), StringComparison.OrdinalIgnoreCase));
            var kind = known == null ? "" : Voices[known].Split(',')[0];
            taken.Add(known != null && !taken.Contains(known)
                ? known
                : Voices.Where(v => !taken.Contains(v.Key)).OrderByDescending(v => v.Value.StartsWith(kind + ",", StringComparison.Ordinal)).ThenBy(_ => random.Next()).First().Key);
        }

        return taken;
    }
}
