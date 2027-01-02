/// <summary>Measures how well the imitation works, with the made-up characters. How to run it is in ringer-spec.md.</summary>
public partial class RingerApp
{
    /// <summary>Other companies' models than the one that writes.</summary>
    private static readonly LLMModel[] Judges = [LLMModel.Gpt61Terra, LLMModel.Gemini38Flash];

    /// <summary>What the judges have read, always the same, as friends who know each other. So a change comes only from what the Ringer has read.</summary>
    private const int JudgesRead = 8;

    private const string JudgePrompt =
        """
        A person has written the lines you get first. Then come one question and two answers, A and B. One was written by that same person and the other by an AI that imitates them.
        Say which one the person wrote. Go by how they write and by what they would think of, and be suspicious of what is too clever or too neat.
        """;

    public sealed class Ruling
    {
        [Ikon.Common.Description("A or B")]
        public string Real { get; set; } = "";
    }

    /// <summary>One imitation and what the judges said about it.</summary>
    /// <param name="Found">How many of the judges found the real answer.</param>
    public sealed record Trial(string Writer, string Question, int Read, string Way, string Real, string Fake, int Found, int Judged);

    /// <param name="read">How many lines by the writer the Ringer gets.</param>
    /// <param name="way">"ringer"; "plain" for a model that is only asked the question; "other" for another writer's real answer. The last two show what the judges can do.</param>
    /// <param name="writer">The model that imitates. Empty for the one in the game.</param>
    [RequireRole("admin")]
    [Function(Name = "measure", Description = "Measures the imitation with made-up writers", Visibility = FunctionVisibility.External)]
    public async Task<string> MeasureAsync(int read, string way, string writer = "", int most = 48)
    {
        var model = writer.Length == 0 ? Forger.Writer : Enum.Parse<LLMModel>(writer);
        var tasks = _library.Writers.SelectMany((w, i) => w.Answers.Keys.Where(q => _library.In(q, "en").Kind == Kind.Write).Select((q, j) => (Writer: w, Question: q, Turn: i + j))).Take(most).ToList();
        using var desks = new SemaphoreSlim(6);
        var clock = new ConcurrentBag<double>();
        var trials = await Task.WhenAll(tasks.Select(async task =>
        {
            await desks.WaitAsync();

            try
            {
                var question = _library.In(task.Question, "en").Text;
                var samples = _library.SamplesOf(task.Writer, task.Question, read);
                var real = task.Writer.Answers[task.Question];
                var watch = Stopwatch.StartNew();
                var drafts = way switch
                {
                    "plain" => [(await Emerge.Run<Forger.Draft>(model, pass => pass.Command = $"Answer this party game question in one short line: {question}")).Drafts.FirstOrDefault() ?? ""],
                    "other" => [_library.Writers[(_library.Writers.ToList().IndexOf(task.Writer) + 1 + (task.Turn % 5)) % _library.Writers.Count].Answers[task.Question]],
                    _ => await Forger.WriteAsync(question, Kind.Write, samples, CancellationToken.None, model),
                };
                clock.Add(watch.Elapsed.TotalSeconds);
                var fake = drafts.FirstOrDefault(d => !Rules.IsSame(d, real));
                return fake == null ? null : await JudgeAsync(task.Writer.Id, task.Question, question, _library.SamplesOf(task.Writer, task.Question, JudgesRead), read, way, real, fake, task.Turn);
            }
            catch (Exception e)
            {
                Log.Instance.Warning($"A trial failed: {e.Message}");
                return null;
            }
            finally
            {
                desks.Release();
            }
        }));
        var done = trials.OfType<Trial>().ToList();
        return JsonSerializer.Serialize(new
        {
            way,
            read,
            model = model.ToString(),
            trials = done.Count,
            failed = tasks.Count - done.Count,
            found = done.Sum(t => t.Found),
            judged = done.Sum(t => t.Judged),
            seconds = clock.Order().ElementAtOrDefault(clock.Count / 2),
            slowest = clock.DefaultIfEmpty(0).Max(),
            all = done,
        });
    }

    private static async Task<Trial> JudgeAsync(string writer, string id, string question, IReadOnlyList<Sample> samples, int read, string way, string real, string fake, int turn)
    {
        // Each judge gets the real one first in half of the pairs
        var rulings = await Task.WhenAll(Judges.Select(async (judge, i) =>
        {
            var isRealFirst = (turn + i) % 2 == 0;
            var ruling = await Emerge.Run<Ruling>(judge, pass =>
            {
                pass.SystemPrompt = JudgePrompt;
                pass.Command = $"{string.Join("\n", samples.Select(s => $"- {s.Answer.Text}"))}\n\nThe question: {question}\nA: {(isRealFirst ? real : fake)}\nB: {(isRealFirst ? fake : real)}";
            });
            return ruling.Real.Trim().StartsWith('A') == isRealFirst;
        }));
        return new Trial(writer, id, read, way, real, fake, rulings.Count(r => r), rulings.Length);
    }
}
