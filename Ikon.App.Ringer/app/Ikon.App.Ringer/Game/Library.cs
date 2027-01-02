/// <summary>The ready questions, the made-up characters and the Ringer's lines, from the app's private files.</summary>
public sealed class Library(
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> questions,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>> lines,
    IReadOnlyList<Library.Writer> writers,
    IReadOnlyList<Duel> duels)
{
    /// <summary>A made-up character with everything they answer.</summary>
    /// <param name="Hello">What the Ringer has read by them before the first round.</param>
    /// <param name="Answers">By the id of the question.</param>
    public sealed record Writer(string Id, string Name, int Color, IReadOnlyList<string> Hello, IReadOnlyDictionary<string, string> Answers, IReadOnlyList<IReadOnlyList<int>> Face)
    {
        /// <summary>The character sits at the table under this id.</summary>
        public string Seat => $"character-{Id}";

        public Player ToPlayer() => new(Seat, Name, Color, Face, IsMadeUp: true) { Samples = [.. Hello.Select(h => new Sample(Kind.Write, "", Answer.Of(h)))] };
    }

    /// <summary>An imitation of a character that the Ringer made before, for the first page.</summary>
    public sealed record ReadyDuel(string Writer, string Question, string Fake);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public IReadOnlyList<Writer> Writers => writers;

    /// <summary>What the first page can show, in English like the characters.</summary>
    public IReadOnlyList<Duel> Duels => duels;

    public static Library Read(string questions, string lines, string writers, string duels)
    {
        var asked = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(questions)!;
        var people = JsonSerializer.Deserialize<List<Writer>>(writers, Json)!;
        return new Library(
            asked.ToDictionary(q => q.Key, IReadOnlyDictionary<string, string> (q) => q.Value),
            JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, List<string>>>>(lines)!
                .ToDictionary(l => l.Key, IReadOnlyDictionary<string, IReadOnlyList<string>> (l) => l.Value.ToDictionary(v => v.Key, IReadOnlyList<string> (v) => v.Value)),
            people,
            [.. JsonSerializer.Deserialize<List<ReadyDuel>>(duels, Json)!.Select(d =>
            {
                var writer = people.First(w => w.Id == d.Writer);
                return new Duel(writer.Seat, new Question(d.Question, Kind.Write, asked[d.Question]["en"]), Answer.Of(writer.Answers[d.Question]), Answer.Of(d.Fake), true, Shown);
            })]);
    }

    /// <summary>How many lines by the character the first page shows, and the Ringer had read.</summary>
    public const int Shown = 3;

    /// <summary>The first lines by a character that say nothing about a question: their greetings, and then what they answered to others.</summary>
    public IReadOnlyList<Sample> SamplesOf(Writer writer, string except, int most) =>
        [.. writer.Hello.Select(h => new Sample(Kind.Write, "", Answer.Of(h))).Concat(writer.Answers.Where(a => a.Key != except).Select(a => new Sample(Kind.Write, In(a.Key, "en").Text, Answer.Of(a.Value)))).Take(most)];

    /// <summary>The character of a ready duel.</summary>
    public Writer WriterOf(Duel duel) => writers.First(w => w.Seat == duel.Who);

    public Question In(string id, string language) => new(id, Enum.Parse<Kind>(questions[id]["kind"]), questions[id].GetValueOrDefault(language) ?? questions[id]["en"]);

    /// <summary>The questions of a game, none twice in a room as long as there are new ones. The ones that people wrote come first.</summary>
    public IReadOnlyList<Question> Pick(IReadOnlyList<Kind> kinds, IReadOnlyList<Question> waiting, IReadOnlyCollection<string> asked, string language, Random random)
    {
        var own = new Queue<Question>(waiting);
        var taken = new List<string>(asked);
        return [.. kinds.Select(kind =>
        {
            if (kind is Kind.Write or Kind.Table && own.TryDequeue(out var question))
            {
                return question with { Kind = kind };
            }

            var all = questions.Keys.Where(id => questions[id]["kind"] == kind.ToString()).ToArray();
            var fresh = all.Where(id => !taken.Contains(id)).ToArray();
            var id = random.GetItems(fresh.Length > 0 ? fresh : [.. all.Where(q => q != taken.LastOrDefault())], 1)[0];
            taken.Add(id);
            return In(id, language);
        })];
    }

    /// <summary>One of the Ringer's lines for a moment, such as "caught".</summary>
    public string Line(string moment, string language, Random random)
    {
        var all = lines[moment].GetValueOrDefault(language) ?? lines[moment]["en"];
        return all[random.Next(all.Count)];
    }
}
