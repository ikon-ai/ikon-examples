/// <summary>The ready phrases of one language, from private/phrases. They need no AI, so they are said at once.</summary>
/// <param name="Times">How to say "for the second time" and so on, from the second to the sixth.</param>
/// <param name="Places">How to say "second" and so on, from the first to the eighth.</param>
public sealed record Phrases(IReadOnlyList<string> Times, IReadOnlyList<string> Places, IReadOnlyDictionary<string, IReadOnlyList<string>> Lines)
{
    /// <summary>What a phrase may have in braces.</summary>
    public static readonly string[] Blanks = ["a", "b", "turn", "times", "place", "count", "laps"];

    // Lines said lately, so that nothing is said twice soon
    private readonly Queue<string> _said = new();

    public static Phrases FromJson(string json) => JsonSerializer.Deserialize<Phrases>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new JsonException("The phrases are empty");

    /// <summary>A new book with the same lines, for a race of its own.</summary>
    public Phrases Copy() => new(Times, Places, Lines);

    /// <param name="isNeeded">Something has happened, so an old line is better than none.</param>
    /// <returns>A line about the news with everything filled in, or null when there is none for it.</returns>
    public string? Say(News news, Random luck, bool isNeeded = true)
    {
        var values = new Dictionary<string, string>
        {
            ["a"] = news.A,
            ["b"] = news.B,
            ["turn"] = news.Turn > 0 ? news.Turn.ToString(CultureInfo.InvariantCulture) : "",
            ["times"] = news.Count >= 2 && news.Count - 2 < Times.Count ? Times[news.Count - 2] : "",
            ["place"] = news.Count >= 1 && news.Count <= Places.Count ? Places[news.Count - 1] : "",
            ["count"] = news.Count.ToString(CultureInfo.InvariantCulture),
            ["laps"] = HeatRules.Laps.ToString(CultureInfo.InvariantCulture),
        };
        var lines = Lines.GetValueOrDefault(JsonNamingPolicy.CamelCase.ConvertName(news.Moment.ToString())) ?? [];
        // A line with a blank that has no value can't be said
        var usable = lines.Where(line => values.All(v => v.Value.Length > 0 || !line.Contains($"{{{v.Key}}}"))).ToList();
        var unsaid = usable.Where(line => !_said.Contains(line)).ToList();
        var from = unsaid.Count > 0 || !isNeeded ? unsaid : usable;

        if (from.Count == 0)
        {
            return null;
        }

        var chosen = from[luck.Next(from.Count)];
        _said.Enqueue(chosen);

        if (_said.Count > 20)
        {
            _said.Dequeue();
        }

        // In one go, because somebody may be called "{b}"
        var filled = Regex.Replace(chosen, @"\{(\w+)\}", m => values.GetValueOrDefault(m.Groups[1].Value, m.Value));
        // "third time today" may open a sentence
        return Regex.Replace(filled, @"(^|[.!?] )(\p{Ll})", m => m.Groups[1].Value + m.Groups[2].Value.ToUpperInvariant());
    }
}
