using System.Net;
using System.Collections.Immutable;

/// <summary>Asks the models. The quick one reads pages, the careful one plans, checks and writes, and each takes over when the other is late or fails.</summary>
public sealed class Models : IMind
{
    // The providers of both models keep words for a while against abuse, and neither learns from them (data/ai/ai_models.json, dataPolicy)
    private const int MostToCheck = 10_000;
    private const LLMModel Quick = LLMModel.Gemini35FlashLite;
    private const LLMModel Careful = LLMModel.Claude55Haiku;
    private const int LongestPage = 24_000;

    // The share of the longest time after which the second model is asked too
    private const double PatienceWithFirst = 0.35;

    public async Task<Understood> UnderstandAsync(string wish, string question, string answer, CancellationToken stop)
    {
        var asked = question.Length > 0 ? $"\nYou asked: «{question}»\nThey answered: «{answer}»" : "";
        var plan = await AskAsync<Script.Plan>(Script.Understand, $"Today is {Questions.Day(DateTime.UtcNow)}.\nThe person says: «{wish}»{asked}", 14, p =>
            p.Language != "en" && Tongue.IsEnglish(wish) ? "The person writes in English, so everything that they get to see has to be in English" : p.Refusal.Length > 0 || (p.Question.Length > 0 && question.Length == 0) ? null : p.Trails.All(t => t.Searches.Count == 0) ? "There is no trail with a search" : p.Title.Length == 0 ? "There is no title" : null, stop);
        return plan.Refusal.Length > 0 ? new Understood(null, Refusal: Script.Short(plan.Refusal, 260))
            : plan.Question.Length > 0 && question.Length == 0 ? new Understood(null, Question: Script.Short(plan.Question, 200))
            : new Understood(plan.ToBrief([]));
    }

    public async Task<IReadOnlyList<int>> ChooseAsync(Errand errand, Job search, IReadOnlyList<Hit> hits, CancellationToken stop)
    {
        try
        {
            return (await AskAsync<Script.Choice>(Script.Choose, Questions.AskChoose(errand, search, hits, Questions.NewMark()), 7, c => c.Pages.Count == 0 && hits.Count > 3 ? "Choose at least one" : null, stop, Quick, Careful)).Pages;
        }
        catch (InvalidOperationException)
        {
            // The order of the search is good enough
            return [.. Enumerable.Range(0, hits.Count)];
        }
    }

    public async Task<Notes> ReadAsync(Errand errand, Job job, PageText page, CancellationToken stop)
    {
        var reading = await AskAsync<Script.Reading>(Script.Read, Questions.AskRead(errand, job, page, Questions.NewMark(), LongestPage), 24, _ => null, stop, Quick, Careful);

        return new Notes([.. reading.Choices.Select(c => new Found(c.Name, c.What, c.Link, c.Against, [.. c.Facts.Select(f => f.ToFact())]))], reading.Useless, reading.GivesOrders);
    }

    public async Task<IReadOnlyList<Meaning>> CheckAsync(IReadOnlyList<Claim> claims, CancellationToken stop)
    {
        // Another model than the one that read the page looks first, as it makes other mistakes
        return (await AskAsync<Script.Meanings>(Script.Check, Questions.AskCheck(claims, Questions.NewMark()), 16, m => m.All.Count == claims.Count ? null : $"Give {claims.Count} answers, not {m.All.Count}", stop)).All.ConvertAll(a => a.Meaning);
    }

    public async Task<Change> ChangeAsync(Errand errand, string said, CancellationToken stop)
    {
        var brief = errand.Brief!;
        var turned = await AskAsync<Script.Turned>(Script.Steer, Questions.AskChange(errand, said, Questions.NewMark()), 14, _ => null, stop);
        return new Change(
            Script.Short(turned.Refusal, 260),
            Script.ToConditions(turned.Conditions, brief.Conditions),
            [.. turned.Avoid.Select(a => Script.Short(a, 60)).Where(a => a.Length > 0).Take(8)],
            turned.Drop.DistinctBy(d => d.Choice).ToDictionary(d => d.Choice, d => d.Why.Length > 0 ? Script.Short(d.Why, 50) : Script.Short(said, 50)),
            turned.TakeBack, turned.SkipJobs, turned.LookCloser,
            [.. turned.Searches.Select(s => Script.Short(s, 120)).Where(s => s.Length > 0)]);
    }

    public async Task<Words> WriteAsync(Errand errand, IReadOnlyList<Option> picks, IReadOnlyList<string> wrong, CancellationToken stop)
    {
        var written = await AskAsync<Script.LastWords>(Script.Write, $"{Questions.About(errand)}\n\n{Questions.Known(errand, picks, Questions.NewMark())}{(wrong.Count > 0 ? $"\n\nYou wrote this before, and it was wrong. Say only what is certain:\n{string.Join('\n', wrong)}" : "")}", 14, _ => null, stop);
        return new Words(Script.Short(WebUtility.HtmlDecode(written.Summary), 220), written.Whys.Where(w => w.Choice >= 1 && w.Choice <= picks.Count).DistinctBy(w => w.Choice).ToDictionary(w => picks[w.Choice - 1].Id, w => Script.Short(WebUtility.HtmlDecode(w.Why), 180)), PageText.Clip(WebUtility.HtmlDecode(written.Message).Trim(), 1200));
    }

    public async Task<IReadOnlyList<string>> HoldAsync(Errand errand, IReadOnlyList<Option> picks, IReadOnlyList<string> sentences, CancellationToken stop) =>
        (await AskAsync<Script.Holds>(Script.Hold, $"The errand: «{errand.Wish}»\n\n{Questions.Known(errand, picks, Questions.NewMark())}\n\nSentences:\n{string.Join('\n', sentences.Select((s, i) => $"{i + 1}. {s}"))}", 10, h => h.All.Count == sentences.Count ? null : $"Give {sentences.Count} answers, not {h.All.Count}", stop)).All.ConvertAll(s => s is { Follows: false, Doubt.Length: 0 } ? "It doesn't follow from the facts" : s.Doubt);

    public async Task<bool> IsFitAsync(string words, CancellationToken stop) =>
        (await Task.WhenAll(words.Chunk(MostToCheck).Select(part => IsPartFitAsync(new string(part), stop)))).All(isFit => isFit);

    private static async Task<bool> IsPartFitAsync(string words, CancellationToken stop)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var classifier = new Classifier(ClassificationModel.OpenAIOmniModeration);
                var result = await classifier.ClassifyAsync([new ClassificationInput { Text = words }], stop).WaitAsync(TimeSpan.FromSeconds(6), stop);
                return Fitness.IsFit(result.Details.Select(d => (d.OriginalCategory, (double)d.Score)));
            }
            catch (Exception e) when (attempt == 1 && !stop.IsCancellationRequested)
            {
                Log.Instance.Warning($"Whether some words are fit to show is asked again, as the first try failed: {e.Message}");
            }
        }
    }

    /// <summary>Asks one model, and another one beside it when the first is slow or its answer is of no use. The first good answer counts.</summary>
    private static async Task<T> AskAsync<T>(string system, string question, int seconds, Func<T, string?> refuse, CancellationToken stop, LLMModel first = Careful, LLMModel second = Quick) where T : class
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var longest = TimeSpan.FromSeconds(seconds);
        var one = TryAsync(first, system, question, longest, refuse, end.Token);
        await Task.WhenAny(one, Task.Delay(longest * PatienceWithFirst, end.Token));
        stop.ThrowIfCancellationRequested();

        if (one.IsCompleted && (await one).Answer is { } quick)
        {
            return quick;
        }

        var problem = one.IsCompleted ? (await one).Problem : "";
        var two = TryAsync(second, system, problem.Length > 0 ? $"{question}\n\nAn earlier answer was refused: {problem}" : question, longest, refuse, end.Token);
        var sooner = await Task.WhenAny(one.IsCompleted ? two : one, two);
        var answer = (await sooner).Answer ?? (await (sooner == two ? one : two)).Answer;
        await end.CancelAsync();
        stop.ThrowIfCancellationRequested();
        return answer ?? throw new InvalidOperationException($"No model gave a usable {typeof(T).Name}");
    }

    private static async Task<(T? Answer, string Problem)> TryAsync<T>(LLMModel model, string system, string question, TimeSpan longest, Func<T, string?> refuse, CancellationToken stop) where T : class
    {
        var watch = Stopwatch.StartNew();
        using var late = CancellationTokenSource.CreateLinkedTokenSource(stop);
        late.CancelAfter(longest);

        try
        {
            var answer = await Emerge.Run<T>(model, new LLMContext(), pass =>
            {
                pass.SystemPrompt = system;
                pass.Command = question;
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.MaxRetries = 1;
            }, late.Token).AsTask().WaitAsync(late.Token);

            Log.Instance.Debug(string.Create(CultureInfo.InvariantCulture, $"{model} gave {typeof(T).Name} in {watch.Elapsed.TotalSeconds:0.0} s"));
            return refuse(answer) is { } problem ? (null, problem) : (answer, "");
        }
        catch (Exception) when (stop.IsCancellationRequested)
        {
            // The other model was quicker, or nobody needs the answer any more
            return (null, "");
        }
        catch (Exception e)
        {
            Log.Instance.Warning(string.Create(CultureInfo.InvariantCulture, $"{model} gave no {typeof(T).Name} after {watch.Elapsed.TotalSeconds:0.0} s: {e.Message}"));
            return (null, "");
        }
    }
}
