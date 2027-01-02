/// <summary>Something said: how it is read aloud and how it is written on the screen.</summary>
public sealed record Said(string Spoken, string Shown);

/// <summary>What the radio says in one language when it has to be quick. A phrase has several ways to say it, and rules fill in its words.</summary>
/// <param name="Phrases">By key, each with its ways to say it. private/phrases/en.json has the keys.</param>
public sealed partial class Phrasebook(string language, IReadOnlyDictionary<string, string[]> phrases)
{
    [GeneratedRegex(@"\{([a-z]+)\}")]
    private static partial Regex Slot();

    private readonly ConcurrentDictionary<string, int> _turn = new();

    public string Language => language;

    public IReadOnlyDictionary<string, string[]> Phrases => phrases;

    public static Phrasebook FromJson(string language, string json) => new(language, JsonSerializer.Deserialize<Dictionary<string, string[]>>(json)!);

    /// <summary>One way to say a phrase, another one each time.</summary>
    public Said Say(string key, IReadOnlyDictionary<string, Word> words)
    {
        var ways = phrases.TryGetValue(key, out var found) ? found : throw new KeyNotFoundException($"The {language} phrasebook has no \"{key}\"");
        var way = _turn.AddOrUpdate(key, _ => Random.Shared.Next(ways.Length), (_, last) => (last + 1) % ways.Length);
        return Fill(ways[way], words);
    }

    /// <summary>Puts the words into a sentence. Every slot has to have one.</summary>
    public Said Fill(string sentence, IReadOnlyDictionary<string, Word> words)
    {
        var said = Part(sentence, words);
        return new Said(Tidy(said.Spoken), Tidy(said.Shown));
    }

    private Said Part(string sentence, IReadOnlyDictionary<string, Word> words)
    {
        string With(Func<Said, string> pick) => Slot().Replace(sentence, m => pick(In(words[m.Groups[1].Value])));
        return new Said(With(s => s.Spoken), With(s => s.Shown));
    }

    public static IEnumerable<string> SlotsOf(string sentence) => Slot().Matches(sentence).Select(m => m.Groups[1].Value);

    private static string Tidy(string sentence)
    {
        // "the {place}", where the place is "the lighthouse"
        sentence = sentence.Replace("the the ", "the ", StringComparison.OrdinalIgnoreCase);
        return sentence.Length > 0 ? char.ToUpperInvariant(sentence[0]) + sentence[1..] : sentence;
    }

    private Said In(Word word) => word switch
    {
        Word.Name name => new Said(name.Text, name.Text),
        Word.Term term => Part(phrases[term.Key][0], Nothing),
        Word.Heading heading => Digits(Geo.Spoken(heading.Degrees)),
        Word.Number number => new Said($"{number.Value}", $"{number.Value}"),
        Word.Metres { Value: >= 950 } metres => Part(phrases["kilometres"][0], new Dictionary<string, Word> { ["n"] = new Word.Number((int)MathF.Round(metres.Value / 1000)) }),
        Word.Metres metres => Part(phrases["metres"][0], new Dictionary<string, Word> { ["n"] = new Word.Number(Math.Max(10, (int)MathF.Round(metres.Value / (metres.Value < 200 ? 10 : 50)) * (metres.Value < 200 ? 10 : 50))) }),
        Word.Minutes minutes => Part(phrases["minutes"][0], new Dictionary<string, Word> { ["n"] = new Word.Number(minutes.Value) }),
        Word.Speed speed => Part(phrases["speed"][0], new Dictionary<string, Word> { ["n"] = new Word.Number((int)MathF.Round(speed.Value * 3.6f / 5) * 5) }),
        Word.Wind wind => Part(phrases["wind"][0], new Dictionary<string, Word> { ["from"] = new Word.Heading(wind.Weather.WindFrom), ["knots"] = new Word.Number(wind.Weather.Knots) }),
        Word.Clock clock => new Said($"{(int)clock.Hour}:{(int)(clock.Hour % 1 * 6) * 10:00}", $"{(int)clock.Hour}:{(int)(clock.Hour % 1 * 6) * 10:00}"),
        _ => throw new ArgumentOutOfRangeException(nameof(word)),
    };

    private static readonly IReadOnlyDictionary<string, Word> Nothing = new Dictionary<string, Word>();

    // Spaces make a voice read the digits one by one, as on a real radio
    private static Said Digits(int heading) => new(string.Join(' ', $"{heading:000}".AsEnumerable()), $"{heading:000}");

    /// <summary>Whether a translation can take the place of the original: the same phrases, each with the same slots.</summary>
    public static string? WhyNotUse(IReadOnlyDictionary<string, string[]> original, IReadOnlyDictionary<string, string[]> translated)
    {
        foreach (var (key, ways) in original)
        {
            if (!translated.TryGetValue(key, out var others) || others.Length == 0 || others.Any(string.IsNullOrWhiteSpace))
            {
                return $"\"{key}\" is missing";
            }

            var known = ways.SelectMany(SlotsOf).ToHashSet();

            if (others.FirstOrDefault(o => !SlotsOf(o).All(known.Contains) || o.Contains('{') != SlotsOf(o).Any()) is { } wrong)
            {
                return $"\"{key}\" has a slot that nothing fills: {wrong}";
            }

            // A heading that the translation leaves out would send nobody anywhere
            if (ways.All(w => SlotsOf(w).Contains("heading")) && !others.All(o => SlotsOf(o).Contains("heading")))
            {
                return $"\"{key}\" lost its heading";
            }
        }

        return null;
    }
}
