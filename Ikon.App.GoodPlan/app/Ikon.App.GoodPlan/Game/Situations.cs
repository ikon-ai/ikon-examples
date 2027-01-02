/// <summary>
/// The situations that come with the app. Add one by writing its line in public/situations/situations.json and putting a picture with the same
/// name beside it. Only English is needed: a language without a line gets the English one.
/// </summary>
public sealed class Situations(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> lines)
{
    public const string File = "situations/situations.json";

    public static Situations Read(string json) => new(JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(json)!
        .ToDictionary(s => s.Key, IReadOnlyDictionary<string, string> (s) => s.Value));

    /// <summary>One that hasn't been played, or any other when all have.</summary>
    public Situation Pick(IReadOnlyCollection<string> played, string language, Random random)
    {
        var fresh = lines.Keys.Where(id => !played.Contains(id)).ToArray();
        return In(random.GetItems(fresh.Length > 0 ? fresh : [.. lines.Keys.Where(id => id != played.LastOrDefault())], 1)[0], language);
    }

    /// <summary>The same situation in another language. One that somebody wrote stays as it is.</summary>
    public Situation Translate(Situation situation, string language) => lines.ContainsKey(situation.Id) ? In(situation.Id, language) : situation;

    private Situation In(string id, string language) => new(id, lines[id].GetValueOrDefault(language) ?? lines[id]["en"], $"/situations/{id}.jpg");
}
