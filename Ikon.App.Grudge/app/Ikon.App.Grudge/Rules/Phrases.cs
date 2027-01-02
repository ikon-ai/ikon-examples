/// <summary>
/// The boss's ready lines in one language, from private/phrases. Whatever he claims about a person is said with one of these and the
/// numbers from the counts, never in the words of an AI.
/// </summary>
/// <param name="Threats">What he does about a habit.</param>
/// <param name="Deaf">What he says when no answer comes.</param>
public sealed record Phrases(
    IReadOnlyDictionary<HabitKind, string[]> Facts, IReadOnlyDictionary<HabitKind, string[]> FactsAboutAll, IReadOnlyDictionary<HabitKind, string[]> Threats,
    string[] Began, string[] Nothing, string[] Won, string[] Beaten, string[] Deaf, string[] Hello)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    public static Phrases FromJson(string json) => JsonSerializer.Deserialize<Phrases>(json, Json) ?? throw new JsonException("The phrases are empty");

    public static string One(string[] lines, Random luck) => lines[luck.Next(lines.Length)];

    /// <summary>The fact, with the person's name and the true numbers.</summary>
    public string Fact(Habit habit, Random luck)
    {
        var values = new Dictionary<string, string>
        {
            ["name"] = habit.Name ?? "",
            ["friend"] = habit.Friend ?? "",
            ["n"] = habit.N.ToString(CultureInfo.InvariantCulture),
            ["of"] = habit.Of.ToString(CultureInfo.InvariantCulture),
        };
        // In one go, because somebody may be called "{n}"
        return Regex.Replace(One((habit.Name == null ? FactsAboutAll : Facts)[habit.Kind], luck), @"\{(\w+)\}", m => values.GetValueOrDefault(m.Groups[1].Value, m.Value));
    }

    public string Threat(HabitKind kind, Random luck) => One(Threats[kind], luck);
}
